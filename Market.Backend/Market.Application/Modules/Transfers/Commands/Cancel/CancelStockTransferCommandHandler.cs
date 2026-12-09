using Market.Application.Modules.Transfers.Common;

namespace Market.Application.Modules.Transfers.Commands.Cancel;

/// <summary>
/// Polica (#18): the source manager cancels a transfer before shipping. 404 when it does not exist, 403 for anyone who
/// is not the SOURCE pharmacy's manager, 409 when it was already shipped, received, rejected or cancelled
/// (StockTransferEntity.Cancel).
/// </summary>
/// <remarks>
/// Issue #18 says "by the requester". The requester is the manager of the source pharmacy, and the roles of the issue say
/// "request, cancel: manager of the source pharmacy"; so the check is by PHARMACY, not by RequestedById. That way a new
/// manager of the same pharmacy (the old one left) can still withdraw the requests their pharmacy made.
/// A cancelled transfer stays in the list as a record; nothing is deleted, and stock does not change.
/// </remarks>
public sealed class CancelStockTransferCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<CancelStockTransferCommand, Unit>
{
    public async Task<Unit> Handle(CancelStockTransferCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetTransferManagerPharmacyIdAsync(ct);

        // Loaded with the source stock item: its PharmacyId is the source pharmacy.
        var transfer = await ctx.LoadTransferForChangeAsync(request.Id, ct);

        if (transfer.FromStockItem.PharmacyId != pharmacyId)
            throw new MarketForbiddenException("Transfer otkazuje voditelj izvorne apoteke.");

        // The entity decides whether cancelling is allowed in the current status (MarketDomainException → 409).
        transfer.Cancel();

        // RowVersion check: if the destination approved or rejected it a moment ago, this save gets 409 and the screen
        // reloads the real state.
        await ctx.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
