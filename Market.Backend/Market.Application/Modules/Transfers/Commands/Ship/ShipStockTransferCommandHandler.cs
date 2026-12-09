using Market.Application.Modules.ExpiryAlerts.Common;
using Market.Application.Modules.Stock.Common;
using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Commands.Ship;

/// <summary>
/// Polica (#19): ships an approved transfer. The source stock item goes down by the transfer's quantity, the transfer
/// becomes Shipped with the source's average cost frozen in UnitCostSnapshot, a StockMovement (TransferOut) is written,
/// and, when the shelf is now empty, the open expiry alerts of that stock item get Resolution = Transferred. All of it
/// in ONE SaveChangesAsync (issue #19: "each step in one SaveChangesAsync").
/// </summary>
/// <remarks>
/// Answers: 404 no such transfer; 403 for anyone who is not a manager or pharmacist of the SOURCE pharmacy; 409 when it
/// is not Approved, the batch has expired or was recalled, the shelf no longer has the packs (dispensed after the
/// approval), the destination was deactivated, or someone changed the same rows at the same moment.
///
/// Concurrency (acceptance criterion: "concurrent ship and dispense on the same stock item cannot go below zero"): this
/// handler and a dispense both load the source stock item with the same RowVersion. Whichever saves second finds no row
/// with that RowVersion (UPDATE … WHERE Id = @id AND RowVersion = @original), gets DbUpdateConcurrencyException, and
/// nothing of it is written. The dispense answers with its own 409; here it is caught below. The StockTransfer row has
/// a RowVersion too, so two users shipping the SAME transfer at once cannot take the packs off the shelf twice.
/// CHECK (Quantity &gt;= 0) on StockItems is the last line of defense.
/// </remarks>
public sealed class ShipStockTransferCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ShipStockTransferCommand, Unit>
{
    public async Task<Unit> Handle(ShipStockTransferCommand request, CancellationToken ct)
    {
        // Issue #19, roles: "Ship: pharmacist or manager of the source pharmacy". The administrator has no pharmacy and
        // gets 403 (the endpoint has the "PharmacyStaff" policy too). The PharmacyId is read from the DATABASE (#8).
        var pharmacyId = await currentUser.GetStockStaffPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // Tracked, with the source stock item and its batch: Ship() checks the batch and decrements the stock item, and
        // SaveChangesAsync writes both rows with their RowVersion checks.
        var transfer = await ctx.LoadTransferForChangeAsync(request.Id, ct);

        // The source pharmacy is the pharmacy of the source stock item (there is no FromPharmacyId column, #18).
        if (transfer.FromStockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Transfer otprema voditelj ili farmaceut izvorne apoteke.");

        // The destination must still be active: it was when it approved, but the administrator may have deactivated it
        // since. Packs sent to a closed pharmacy would stay "in transit" forever. (Receive does not check it: once the
        // packs are on the road they must be booked somewhere.)
        var destinationIsActive = await ctx.Pharmacies
            .AsNoTracking()
            .Where(x => x.Id == transfer.ToPharmacyId)
            .Select(x => x.IsActive)
            .FirstOrDefaultAsync(ct);

        if (!destinationIsActive)
            throw new MarketBusinessRuleException("transfer.ship.inactive",
                "Odredišna apoteka je u međuvremenu deaktivirana i ne može primiti robu; transfer se ne može otpremiti " +
                "(voditelj ga može otkazati).");

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // The entity checks the status, the batch and the packs on the shelf (MarketDomainException → 409), then takes
        // the packs off the source shelf and freezes the cost.
        transfer.Ship(userId, nowUtc, timeProvider.GetToday());

        // The stock log entry of the source: −Quantity, linked to the transfer (issue #19: "StockMovement TransferOut").
        ctx.StockMovements.Add(StockMovementEntity.ForTransferOut(transfer, userId, nowUtc));

        // Issue #19: "source stock item reaches zero → alert Resolution = Transferred" (#16). Nothing happens when packs
        // are left on the shelf.
        await ctx.ResolveAlertsOfEmptiedStockAsync([transfer.FromStockItem], ExpiryAlertResolution.Transferred, ct);

        try
        {
            // ONE SaveChangesAsync = one transaction: the transfer, the stock decrement, the movement and the alerts.
            await ctx.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // A dispense of the same batch, or another user acting on the same transfer, saved first. Nothing of this
            // shipment was written; the user reloads the list and sees the real state (409, original exception kept).
            throw new MarketBusinessRuleException("transfer.ship.changed",
                "Zaliha ili transfer su se u međuvremenu promijenili (npr. drugi korisnik je izdao isti lijek ili je " +
                "transfer već otpremljen). Ništa nije otpremljeno; osvježite listu i pokušajte ponovo.", ex);
        }

        return Unit.Value;
    }
}
