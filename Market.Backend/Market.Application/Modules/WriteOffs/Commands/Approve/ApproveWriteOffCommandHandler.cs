using Market.Application.Modules.ExpiryAlerts.Common;
using Market.Application.Modules.WriteOffs.Common;

namespace Market.Application.Modules.WriteOffs.Commands.Approve;

/// <summary>
/// Polica (#20): approves a write-off. The stock item goes down by the write-off's quantity, the cost is frozen in
/// UnitCostSnapshot (the loss), a StockMovement (WriteOff) is written, and, when the shelf is now empty, the open expiry
/// alerts of that stock item get Resolution = WrittenOff. All in ONE SaveChangesAsync (issue #20).
/// </summary>
/// <remarks>
/// Answers: 404 no such write-off; 403 for anyone who is not the manager of the write-off's pharmacy (acceptance
/// criterion: "pharmacist cannot approve; API returns 403"); 409 when it is no longer Pending, the shelf no longer has
/// the packs, or someone changed the same rows at the same moment.
///
/// Concurrency ("RowVersion as in #15"): the stock item is loaded with its RowVersion. If a dispense, a transfer
/// shipment or another approval changes it between our read and our save, the UPDATE … WHERE RowVersion = @original
/// matches no row, EF Core throws DbUpdateConcurrencyException and nothing of this approval is written (caught below,
/// 409). The write-off row has its own RowVersion, so it cannot be approved and rejected at the same time either.
/// CHECK (Quantity &gt;= 0) on StockItems is the last line of defense.
/// A manager may approve a proposal they made themselves: a pharmacy has one manager, who would otherwise never be able
/// to write anything off.
/// </remarks>
public sealed class ApproveWriteOffCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ApproveWriteOffCommand, Unit>
{
    public async Task<Unit> Handle(ApproveWriteOffCommand request, CancellationToken ct)
    {
        // Issue #20: "only the manager of the pharmacy decides". PharmacyId from the database (#8).
        var pharmacyId = await currentUser.GetWriteOffManagerPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // Tracked, with the stock item (Approve checks and decrements it).
        var writeOff = await ctx.LoadWriteOffForChangeAsync(request.Id, ct);

        // The pharmacy of the write-off is the pharmacy of its stock item.
        if (writeOff.StockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Otpis odobrava voditelj apoteke u kojoj je serija.");

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // The entity checks the status and the packs on the shelf (MarketDomainException → 409), freezes the cost and
        // takes the packs off the shelf.
        writeOff.Approve(userId, nowUtc);

        // The stock log entry: −Quantity, linked to the write-off (issue #20: "StockMovement (WriteOff)").
        ctx.StockMovements.Add(StockMovementEntity.ForWriteOff(writeOff, userId, nowUtc));

        // Issue #20: "set alert Resolution = WrittenOff if the stock item reaches zero" (#16). Nothing happens when packs
        // are left on the shelf.
        await ctx.ResolveAlertsOfEmptiedStockAsync([writeOff.StockItem], ExpiryAlertResolution.WrittenOff, ct);

        try
        {
            // ONE SaveChangesAsync = one transaction: the write-off, the stock decrement, the movement and the alerts.
            await ctx.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new MarketBusinessRuleException("writeOff.approve.changed",
                "Zaliha ili otpis su se u međuvremenu promijenili (npr. drugi korisnik je izdao isti lijek ili je otpis " +
                "već riješen). Ništa nije otpisano; osvježite listu i pokušajte ponovo.", ex);
        }

        return Unit.Value;
    }
}
