using FluentValidation.Results;
using Market.Application.Modules.Dispensing.Common;
using Market.Application.Modules.Stock.Common;

namespace Market.Application.Modules.Dispensing.Commands.Create;

/// <summary>
/// Polica (#15): dispenses medication by FEFO. For every requested line the allocator picks the batches that expire first;
/// every allocation becomes a DispenseItem (with the cost snapshot), a decrement of its StockItem and a StockMovement
/// (Dispense), all saved with ONE SaveChangesAsync.
/// </summary>
/// <remarks>
/// Two phases, like the goods receipt (#13), so that "any line not fully covered → whole dispense rejected, nothing
/// saved" holds:
/// <list type="number">
/// <item>CHECK: allocate every line (DispenseAllocation.PlanAsync) and collect all problems: unknown or deactivated
/// medication, a prescription-only medication on an over-the-counter dispense, not enough usable stock. Any problem →
/// ValidationException (400) with a field error per line, before anything has been changed.</item>
/// <item>APPLY: create the dispense, add the rows (each one decrements its stock item), add the movements, save once.
/// EF Core runs that one SaveChangesAsync in one database transaction: all rows are written or none.</item>
/// </list>
///
/// Concurrency (issue #15): two pharmacists dispense the last packs of the same lot at the same moment. Both load the
/// stock item with the same RowVersion and both decrement it in memory. The first UPDATE (… WHERE Id = @id AND
/// RowVersion = @original) succeeds and SQL Server gives the row a new RowVersion; the second UPDATE matches no row, so
/// EF Core throws DbUpdateConcurrencyException and rolls the whole second dispense back. It is caught below and turned
/// into a 409 "stock changed, try again". The CHECK (Quantity &gt;= 0) is the last line of defense.
/// </remarks>
public sealed class CreateDispenseCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IDispenseNumberGenerator numberGenerator,
    TimeProvider timeProvider)
    : IRequestHandler<CreateDispenseCommand, int>
{
    public async Task<int> Handle(CreateDispenseCommand request, CancellationToken ct)
    {
        // Issue #15: "pharmacist or manager of the pharmacy". The administrator has no pharmacy and gets 403 (the endpoint
        // has the PharmacyStaff policy too). The PharmacyId is read from the DATABASE for this request (#8).
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");
        var today = timeProvider.GetToday();

        // ===== Phase 1: allocate every line and collect all problems =====
        // forUpdate: true → the stock items are TRACKED (they are decremented below) with their RowVersion.
        var plan = await ctx.PlanAsync(pharmacyId, request.Lines, today, forUpdate: true, ct);
        var failures = new List<ValidationFailure>(plan.Failures);

        foreach (var line in plan.Lines)
        {
            var path = $"{nameof(CreateDispenseCommand.Lines)}[{line.Index}]";
            var name = $"{line.Medication.Name} {line.Medication.Strength}";

            // Issue #15: "any line with IsPrescriptionOnly → Type must be Prescription".
            if (line.Medication.IsPrescriptionOnly && request.Type != DispenseType.Prescription)
            {
                failures.Add(new ValidationFailure($"{path}.{nameof(DispenseLineInput.MedicationId)}",
                    $"Lijek {name} se izdaje samo na recept. Odaberite izdavanje na recept i upišite broj recepta."));
            }

            // Issue #15: "any line not fully covered → whole dispense rejected (no partial)". The allocator returned a
            // failure with NO allocations, and the available number for the message.
            if (!line.Allocation.IsSuccess)
            {
                failures.Add(new ValidationFailure($"{path}.{nameof(DispenseLineInput.Quantity)}",
                    $"Nedovoljno zalihe za {name}: traženo {line.Allocation.RequestedQuantity}, " +
                    $"dostupno {line.Allocation.Available} (bez isteklih i povučenih serija)."));
            }
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        // ===== Phase 2: build everything in memory, then save once =====

        // The number: next value of the SQL sequence + the current year in Sarajevo → "DSP-2026-00017". Taken only after
        // the checks above, so a rejected request does not use up a number.
        var sequenceValue = await numberGenerator.GetNextValueAsync(ct);
        var number = DispenseEntity.FormatNumber(today.Year, sequenceValue);
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // The header (Create re-checks the prescription number rule).
        var dispense = DispenseEntity.Create(number, request.Type, request.PrescriptionNumber, pharmacyId, userId, nowUtc);
        ctx.Dispenses.Add(dispense);

        // One row + one movement per allocation (= per batch used). A line of 5 packs taken as 2 from lot C2 and 3 from
        // lot A1 gives two rows and two movements, one on each stock item.
        foreach (var line in plan.Lines)
        {
            foreach (var allocation in line.Allocation.Allocations)
            {
                var stockItem = plan.StockItems[allocation.StockItemId];

                // Decrements the stock item and copies its AverageUnitCost into UnitCostSnapshot (DispenseEntity.AddItem).
                var item = dispense.AddItem(stockItem, allocation.Quantity);

                // The stock log entry of this row (issue #15: "StockMovement (Dispense)"), negative change.
                ctx.StockMovements.Add(StockMovementEntity.ForDispense(stockItem, item, userId, nowUtc));
            }
        }

        // Polica (#16): a stock item this dispense emptied has nothing left to warn about. Its OPEN expiry alerts get
        // Resolution = SoldOut (issue #16: "set by #15 when the stock item reaches zero by that route"), so they leave
        // the header badge. One query for all emptied stock items; saved in the same SaveChangesAsync as the dispense.
        var emptiedStockItemIds = plan.StockItems.Values
            .Where(x => x.Quantity == 0)
            .Select(x => x.Id)
            .ToList();

        if (emptiedStockItemIds.Count != 0)
        {
            var openAlerts = await ctx.ExpiryAlerts
                .Where(x => emptiedStockItemIds.Contains(x.StockItemId) && x.Resolution == ExpiryAlertResolution.None)
                .ToListAsync(ct);

            foreach (var alert in openAlerts)
                alert.Resolve(ExpiryAlertResolution.SoldOut);
        }

        try
        {
            // ONE SaveChangesAsync = one transaction: the dispense, its rows, the stock decrements and the movements
            // (and, since #16, the alerts resolved above).
            await ctx.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // Someone dispensed (or otherwise changed) one of these stock items between our read and our save: the
            // RowVersion no longer matched, nothing of this dispense was written. The allocation was based on old
            // numbers, so the pharmacist has to look at the new preview and confirm again. 409, with the original
            // exception kept as InnerException for the log.
            throw new MarketBusinessRuleException("dispense.stockChanged",
                "Zaliha se u međuvremenu promijenila (drugi korisnik je izdao isti lijek). Ništa nije izdano; " +
                "pregledajte raspodjelu ponovo i potvrdite.", ex);
        }

        return dispense.Id;
    }
}
