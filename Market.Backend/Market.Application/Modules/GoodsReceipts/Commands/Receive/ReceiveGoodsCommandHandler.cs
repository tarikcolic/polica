using System.Globalization;
using FluentValidation.Results;
using Market.Application.Modules.PurchaseOrders.Common;
using Market.Application.Modules.Settings.Common;

namespace Market.Application.Modules.GoodsReceipts.Commands.Receive;

/// <summary>
/// Polica (#13): posts a goods receipt against a purchase order. For every batch row it finds or creates the Batch,
/// finds or creates the StockItem of (pharmacy, batch) and adds the packs (weighted average cost), writes the
/// GoodsReceiptItem and its StockMovement, and registers the quantity on the order line (PO → PartiallyReceived or
/// Received).
/// </summary>
/// <remarks>
/// Two phases, so that "if any row fails, nothing is saved" (acceptance criterion of #13):
/// <list type="number">
/// <item>CHECK every row against the database and collect all problems; any problem → ValidationException (400) with a
/// field error per row, before anything has been changed;</item>
/// <item>APPLY all rows in memory and save them with ONE SaveChangesAsync, which EF Core runs in one database
/// transaction: either every INSERT/UPDATE is written, or (on any database error) none is.</item>
/// </list>
/// The entity methods (BatchEntity.Create, StockItemEntity.Receive, PurchaseOrderEntity.RegisterReceipt) check the same
/// rules once more as a last guard; if one of them throws, it happens before SaveChangesAsync, so nothing is saved
/// either.
/// </remarks>
public sealed class ReceiveGoodsCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IAppSettingsService appSettings,
    TimeProvider timeProvider)
    : IRequestHandler<ReceiveGoodsCommand, Unit>
{
    public async Task<Unit> Handle(ReceiveGoodsCommand request, CancellationToken ct)
    {
        // Issue #13: "user belongs to the PO's pharmacy": a manager or a pharmacist of that pharmacy (403 otherwise).
        var pharmacyId = await currentUser.GetPharmacyStaffPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // The order with its lines, tracked (RegisterReceipt changes them). 404 / 403 as for the other PO commands.
        var order = await ctx.LoadOwnOrderForChangeAsync(request.PurchaseOrderId, pharmacyId, ct);

        // Issue #13: PO status is Sent or PartiallyReceived. Checked first, with one clear message (409).
        if (order.Status is not (PurchaseOrderStatus.Sent or PurchaseOrderStatus.PartiallyReceived))
        {
            throw new MarketBusinessRuleException("goodsReceipt.orderNotOpen",
                $"Na narudžbu {order.Number} se roba ne može zaprimiti: zaprimiti se može samo poslana ili djelimično zaprimljena narudžba.");
        }

        var today = timeProvider.GetToday();
        var settings = await appSettings.GetAsync(ct);

        // Issue #13: ExpiryDate >= today + MinShelfLifeOnReceiptDays (Settings, #11).
        var earliestAcceptedExpiry = today.AddDays(settings.MinShelfLifeOnReceiptDays);

        // Lines of this order by Id, for the lookups below (a Dictionary: O(1) per row instead of a search).
        var lines = order.Items.ToDictionary(x => x.Id);

        // Batches that already exist for the (medication, lot) pairs of this receipt, in ONE query, TRACKED: a stock
        // item and a receipt row will point to them. Key = (MedicationId, normalized lot number).
        var existingBatches = await LoadExistingBatchesAsync(request, lines, ct);

        // ===== Phase 1: check every row, collect all problems =====
        var failures = new List<ValidationFailure>();

        for (var i = 0; i < request.Rows.Count; i++)
        {
            var row = request.Rows[i];
            var path = $"{nameof(ReceiveGoodsCommand.Rows)}[{i}]";

            if (!lines.TryGetValue(row.PurchaseOrderItemId, out var line))
            {
                failures.Add(new ValidationFailure($"{path}.{nameof(ReceiveGoodsRowInput.PurchaseOrderItemId)}",
                    "Odabrana stavka ne pripada ovoj narudžbi."));
                continue;
            }

            var expiry = row.ExpiryDate!.Value; // not null: the validator checked it

            if (expiry < earliestAcceptedExpiry)
            {
                failures.Add(new ValidationFailure($"{path}.{nameof(ReceiveGoodsRowInput.ExpiryDate)}",
                    $"Preostali rok trajanja je kraći od minimalnih {settings.MinShelfLifeOnReceiptDays} dana " +
                    $"(najraniji prihvatljiv rok je {FormatDate(earliestAcceptedExpiry)})."));
            }

            // Issue #13: an existing batch (same medication and lot) must have the same dates, and must not be recalled.
            if (existingBatches.TryGetValue((line.MedicationId, BatchEntity.NormalizeLotNumber(row.LotNumber)), out var batch))
            {
                if (batch.IsRecalled)
                {
                    failures.Add(new ValidationFailure($"{path}.{nameof(ReceiveGoodsRowInput.LotNumber)}",
                        $"Serija {batch.LotNumber} je povučena i ne može se zaprimiti."));
                }
                else if (batch.ManufactureDate != row.ManufactureDate || batch.ExpiryDate != expiry)
                {
                    failures.Add(new ValidationFailure($"{path}.{nameof(ReceiveGoodsRowInput.ExpiryDate)}",
                        $"Serija {batch.LotNumber} već postoji sa datumom proizvodnje {FormatDate(batch.ManufactureDate)} " +
                        $"i rokom {FormatDate(batch.ExpiryDate)}; datumi se moraju poklapati."));
                }
            }
        }

        // Issue #13: ReceivedQuantity + Quantity <= OrderedQuantity (over-delivery is rejected). Per LINE, because two
        // rows (two lots) can deliver the same line. The error goes on the last row of that line.
        foreach (var group in request.Rows
                     .Select((row, index) => (row, index))
                     .Where(x => lines.ContainsKey(x.row.PurchaseOrderItemId))
                     .GroupBy(x => x.row.PurchaseOrderItemId))
        {
            var line = lines[group.Key];
            var remaining = line.OrderedQuantity - line.ReceivedQuantity;
            var total = group.Sum(x => x.row.Quantity);

            if (total > remaining)
            {
                failures.Add(new ValidationFailure(
                    $"{nameof(ReceiveGoodsCommand.Rows)}[{group.Last().index}].{nameof(ReceiveGoodsRowInput.Quantity)}",
                    $"Ukupno za ovu stavku ({total}) je više od preostale količine ({remaining})."));
            }
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        // ===== Phase 2: apply all rows in memory, then save once =====

        // Stock items of this pharmacy for the batches that already exist, in ONE tracked query. Keyed by the batch
        // OBJECT (not its Id), so a batch created in this request (Id still 0) can get its entry in the same dictionary.
        var existingBatchIds = existingBatches.Values.Select(x => x.Id).ToList();
        var storedStock = await ctx.StockItems
            .Where(x => x.PharmacyId == pharmacyId && existingBatchIds.Contains(x.BatchId))
            .ToListAsync(ct);
        var stockByBatch = existingBatches.Values
            .Where(batch => storedStock.Any(stock => stock.BatchId == batch.Id))
            .ToDictionary(batch => batch, batch => storedStock.First(stock => stock.BatchId == batch.Id));

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var row in request.Rows)
        {
            var line = lines[row.PurchaseOrderItemId];
            var lotKey = (line.MedicationId, BatchEntity.NormalizeLotNumber(row.LotNumber));

            // 1) Batch: the stored one, or a new one (added to the dictionary, so a later row of the same lot for the
            //    same medication would reuse it; the validator already forbids that within one line).
            if (!existingBatches.TryGetValue(lotKey, out var batch))
            {
                batch = BatchEntity.Create(line.MedicationId, row.LotNumber, row.ManufactureDate!.Value, row.ExpiryDate!.Value);
                ctx.Batches.Add(batch);
                existingBatches[lotKey] = batch;
            }

            // 2) Stock item of (this pharmacy, this batch): increase the existing one (issue #13) or create it, and
            //    remember the new one, so another row of the same batch would increase it too.
            if (!stockByBatch.TryGetValue(batch, out var stock))
            {
                stock = StockItemEntity.Create(pharmacyId, batch);
                ctx.StockItems.Add(stock);
                stockByBatch[batch] = stock;
            }

            // Weighted average cost first (needs the old quantity), then the quantity (StockItemEntity.Receive).
            stock.Receive(row.Quantity, row.UnitCost);

            // 3) The receipt document row and 4) its stock log entry (one StockMovement per batch row, issue #13).
            var receiptItem = GoodsReceiptItemEntity.Create(
                line, batch, row.Quantity, row.UnitCost, request.DeliveryNoteNumber, userId, nowUtc);
            ctx.GoodsReceiptItems.Add(receiptItem);
            ctx.StockMovements.Add(StockMovementEntity.ForReceipt(stock, receiptItem, userId, nowUtc));

            // 5) The order line's ReceivedQuantity and the order status (PartiallyReceived or Received).
            order.RegisterReceipt(line.Id, row.Quantity);
        }

        // ONE SaveChangesAsync = one transaction: batches, stock items, receipt rows, movements and the order are written
        // together or not at all. A concurrent receipt of the same order or batch is caught by the RowVersion of the
        // order lines / stock items (DbUpdateConcurrencyException → 409, see MarketExceptionHandler).
        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }

    /// <summary>
    /// Stored batches for the (medication, lot) pairs of the request. One query: all lots of the involved medications
    /// whose lot number is among the requested ones; the exact pair is then matched in memory.
    /// </summary>
    private async Task<Dictionary<(int MedicationId, string LotNumber), BatchEntity>> LoadExistingBatchesAsync(
        ReceiveGoodsCommand request, Dictionary<int, PurchaseOrderItemEntity> lines, CancellationToken ct)
    {
        var medicationIds = lines.Values.Select(x => x.MedicationId).Distinct().ToList();
        var lotNumbers = request.Rows.Select(x => BatchEntity.NormalizeLotNumber(x.LotNumber)).Distinct().ToList();

        var batches = await ctx.Batches
            .Where(x => medicationIds.Contains(x.MedicationId) && lotNumbers.Contains(x.LotNumber))
            .ToListAsync(ct);

        return batches.ToDictionary(x => (x.MedicationId, x.LotNumber));
    }

    /// <summary>dd.MM.yyyy., the regional date format of the messages.</summary>
    private static string FormatDate(DateOnly date) => date.ToString("dd.MM.yyyy.", CultureInfo.InvariantCulture);
}
