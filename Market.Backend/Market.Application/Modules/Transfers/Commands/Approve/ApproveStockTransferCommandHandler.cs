using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Commands.Approve;

/// <summary>
/// Polica (#18): the destination manager approves a transfer. 404 when it does not exist, 403 for anyone who is not the
/// DESTINATION pharmacy's manager (the source manager included: nobody approves their own request), 409 when it is not
/// waiting for a decision any more or its batch has expired meanwhile (StockTransferEntity.Approve).
/// </summary>
/// <remarks>
/// Acceptance criterion of #18: "only the destination manager sees Approve/Reject; API enforces it". The Angular screen
/// hides the button; this handler is what really enforces it, because anyone can call the API directly.
/// Stock does not change: only the transfer row is updated.
/// </remarks>
public sealed class ApproveStockTransferCommandHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ApproveStockTransferCommand, Unit>
{
    public async Task<Unit> Handle(ApproveStockTransferCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetTransferManagerPharmacyIdAsync(ct);
        var userId = currentUser.UserId ?? throw new MarketUnauthorizedException("Korisnik nije prijavljen.");

        // Tracked, with the source stock item and batch (Approve checks the batch once more).
        var transfer = await ctx.LoadTransferForChangeAsync(request.Id, ct);

        // Issue #18: approve and reject belong to the manager of the DESTINATION pharmacy (the one that accepts the stock).
        if (transfer.ToPharmacyId != pharmacyId)
            throw new MarketForbiddenException("Transfer odobrava ili odbija voditelj odredišne apoteke.");

        // The destination must still be active (it was when the request was made; the administrator may have
        // deactivated it since). An inactive pharmacy does not receive new stock (#7).
        var destinationIsActive = await ctx.Pharmacies
            .AsNoTracking()
            .Where(x => x.Id == transfer.ToPharmacyId)
            .Select(x => x.IsActive)
            .FirstOrDefaultAsync(ct);

        if (!destinationIsActive)
            throw new MarketBusinessRuleException("transfer.approve.inactive",
                "Vaša apoteka je deaktivirana i ne može primiti transfer.");

        // The entity decides whether approving is allowed in the current status (MarketDomainException → 409).
        transfer.Approve(userId, timeProvider.GetUtcNow().UtcDateTime, timeProvider.GetToday());

        // One UPDATE with "WHERE RowVersion = @original": if the source cancelled it meanwhile, 409 instead of overwriting.
        await ctx.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
