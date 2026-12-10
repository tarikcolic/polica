using FluentValidation.Results;
using Market.Application.Modules.Stock.Common;
using Market.Application.Modules.WriteOffs.Common;

namespace Market.Application.Modules.WriteOffs.Commands.Propose;

/// <summary>
/// Polica (#20): creates a write-off proposal (status Pending) for a batch of the user's own pharmacy.
/// </summary>
/// <remarks>
/// Business rules of issue #20, in the order they are checked:
/// <list type="number">
/// <item>A pharmacist or manager, and only for a stock item of their OWN pharmacy (403 otherwise).</item>
/// <item>The reason exists (not deleted); the quantity is at most the shelf minus the other Pending proposals; a reason
/// with RequiresNote has a note. These come back together as field errors (400), so the dialog shows each one under
/// its field.</item>
/// <item>WriteOffEntity.Propose checks the same rules once more (last guard, 409) and creates the write-off.</item>
/// </list>
/// The batch's expiry and recall flag are NOT checked: expired batches are the main reason for a write-off.
/// Stock does not change here: the stock item is only read, so SaveChangesAsync writes ONE row (the INSERT).
/// Two proposals at the same moment could both see the same available quantity; that is accepted, because nothing
/// leaves the shelf yet: the approval checks the real quantity again with the stock item's RowVersion.
/// </remarks>
public sealed class ProposeWriteOffCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ProposeWriteOffCommand, int>
{
    public async Task<int> Handle(ProposeWriteOffCommand request, CancellationToken ct)
    {
        // 1) Who: issue #20 "pharmacist or manager proposes"; the pharmacy from the database (#8). Admin → 403.
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // 2) The stock item. TRACKED on purpose: the new write-off points to it through its navigation, and EF must see
        //    it as an existing row (Unchanged), not as a new one to insert. Nothing on it is changed.
        var stockItem = await ctx.StockItems.FirstOrDefaultAsync(x => x.Id == request.StockItemId, ct);

        if (stockItem is null)
            throw new ValidationException([new ValidationFailure(nameof(request.StockItemId), "Odabrana serija ne postoji.")]);

        if (stockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Serija nije na zalihi vaše apoteke.");

        // 3) The rules that need the database, collected into field errors (400).
        var failures = new List<ValidationFailure>();

        // The reason: tracked for the same reason as the stock item. A soft-deleted reason is hidden by the global
        // query filter, so it counts as "does not exist".
        var reason = await ctx.WriteOffReasons.FirstOrDefaultAsync(x => x.Id == request.WriteOffReasonId, ct);
        if (reason is null)
            failures.Add(new ValidationFailure(nameof(request.WriteOffReasonId), "Odabrani razlog otpisa ne postoji."));
        else if (reason.RequiresNote && string.IsNullOrWhiteSpace(request.Note))
            // Issue #20: "reason with RequiresNote → Note required".
            failures.Add(new ValidationFailure(nameof(request.Note), $"Za razlog \"{reason.Name}\" napomena je obavezna."));

        // Issue #20: at most the shelf minus the other Pending proposals (one SQL SUM).
        var pendingQuantity = await ctx.GetPendingWriteOffQuantityAsync(stockItem.Id, ct);
        var available = WriteOffEntity.AvailableQuantity(stockItem.Quantity, pendingQuantity);
        if (request.Quantity > available)
        {
            failures.Add(new ValidationFailure(nameof(request.Quantity), pendingQuantity > 0
                ? $"Za otpis je dostupno {available} pakovanja (na stanju {stockItem.Quantity}, već predloženo za otpis {pendingQuantity})."
                : $"Za otpis je dostupno {available} pakovanja."));
        }

        if (failures.Count != 0)
            throw new ValidationException(failures);

        // 4) The entity creates the write-off in status Pending (and checks the rules once more).
        var writeOff = WriteOffEntity.Propose(
            stockItem,
            reason!,
            request.Quantity,
            request.Note,
            pendingQuantity,
            userId,
            timeProvider.GetUtcNow().UtcDateTime);

        ctx.WriteOffs.Add(writeOff);
        await ctx.SaveChangesAsync(ct);

        return writeOff.Id;
    }
}
