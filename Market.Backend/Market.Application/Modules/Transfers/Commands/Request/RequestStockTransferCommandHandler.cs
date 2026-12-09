using FluentValidation.Results;
using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Commands.Request;

/// <summary>
/// Polica (#18): creates a transfer request (status Requested) for a batch of the manager's own pharmacy.
/// </summary>
/// <remarks>
/// Business rules of issue #18, in the order they are checked:
/// <list type="number">
/// <item>Only a manager, and only for a stock item of their OWN pharmacy (403 otherwise).</item>
/// <item>The batch is not expired and not recalled; the destination exists, is active and is not the source; the
/// quantity is at most the AVAILABLE quantity = on the shelf minus what other open transfers already promised. These
/// come back together as field errors (400), so the stepper can show each one where it belongs.</item>
/// <item>StockTransferEntity.Request checks the same rules once more (last guard, 409) and creates the transfer.</item>
/// </list>
/// Acceptance criterion of #18: stock quantities do NOT change. The stock item is loaded only to read it: no method of
/// it is called, so SaveChangesAsync writes ONE row, the INSERT of the transfer (no StockMovement either; #19 adds
/// those at Ship and Receive).
/// Two requests at the same moment could both see the same available quantity. That is accepted here, because nothing
/// leaves the shelf yet: Ship (#19) checks the real quantity again with the stock item's RowVersion.
/// </remarks>
public sealed class RequestStockTransferCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<RequestStockTransferCommand, int>
{
    public async Task<int> Handle(RequestStockTransferCommand request, CancellationToken ct)
    {
        // 1) Who: the manager's own pharmacy, from the database (#8).
        var pharmacyId = await currentUser.GetTransferManagerPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // 2) The source stock item WITH its batch (expiry date, lot, recall flag). TRACKED on purpose: the new transfer
        //    points to it through its navigation (FromStockItem), and EF must see it as an existing row (Unchanged), not
        //    as a new one to insert. Nothing on it is changed.
        var stockItem = await ctx.StockItems
            .Include(x => x.Batch)
            .FirstOrDefaultAsync(x => x.Id == request.StockItemId, ct);

        if (stockItem is null)
            throw new ValidationException([new ValidationFailure(nameof(request.StockItemId), "Odabrana serija ne postoji.")]);

        // Issue #18: request and cancel are for the manager of the SOURCE pharmacy.
        if (stockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Serija nije na zalihi vaše apoteke.");

        // 3) The rules that need the database, collected into field errors (400).
        var today = timeProvider.GetToday();
        var failures = new List<ValidationFailure>();

        // Batch usable: the same rule as FEFO (#15): expired = expiry day today or earlier.
        if (stockItem.Batch.IsRecalled)
            failures.Add(new ValidationFailure(nameof(request.StockItemId),
                $"Serija {stockItem.Batch.LotNumber} je povučena i ne može se premjestiti."));
        else if (stockItem.Batch.ExpiryDate <= today)
            failures.Add(new ValidationFailure(nameof(request.StockItemId),
                $"Serija {stockItem.Batch.LotNumber} je istekla i ne može se premjestiti; predložite otpis."));

        // Destination: exists (and is not soft-deleted: global query filter), is active, is not the source.
        var destination = await ctx.Pharmacies
            .AsNoTracking()
            .Where(x => x.Id == request.ToPharmacyId)
            .Select(x => new { x.Code, x.Name, x.IsActive })
            .FirstOrDefaultAsync(ct);

        if (destination is null)
            failures.Add(new ValidationFailure(nameof(request.ToPharmacyId), "Odabrana apoteka ne postoji."));
        else if (!destination.IsActive)
            failures.Add(new ValidationFailure(nameof(request.ToPharmacyId),
                $"Apoteka {destination.Code} {destination.Name} je deaktivirana i ne može primiti transfer."));
        else if (request.ToPharmacyId == stockItem.PharmacyId)
            failures.Add(new ValidationFailure(nameof(request.ToPharmacyId),
                "Odredišna apoteka mora biti različita od izvorne."));

        // Quantity: at most what is on the shelf and not yet promised to another open transfer (one SQL SUM).
        var openTransferQuantity = await ctx.GetOpenTransferQuantityAsync(stockItem.Id, ct);
        var available = StockTransferEntity.AvailableQuantity(stockItem.Quantity, openTransferQuantity);
        if (request.Quantity > available)
        {
            failures.Add(new ValidationFailure(nameof(request.Quantity), openTransferQuantity > 0
                ? $"Dostupno je {available} pakovanja (na stanju {stockItem.Quantity}, već u otvorenim transferima {openTransferQuantity})."
                : $"Dostupno je {available} pakovanja."));
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        // 4) The entity creates the transfer in status Requested (and checks the rules once more).
        var transfer = StockTransferEntity.Request(
            stockItem,
            request.ToPharmacyId,
            request.Quantity,
            request.Reason!,
            openTransferQuantity,
            userId,
            timeProvider.GetUtcNow().UtcDateTime,
            today);

        ctx.StockTransfers.Add(transfer);
        await ctx.SaveChangesAsync(ct);

        return transfer.Id;
    }
}
