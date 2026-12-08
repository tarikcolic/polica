using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Cancel;

/// <summary>
/// Polica (#12): cancels a purchase order. A cancelled order stays in the list (status Otkazana) as a record; nothing
/// is deleted.
/// </summary>
public sealed class CancelPurchaseOrderCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser)
    : IRequestHandler<CancelPurchaseOrderCommand, Unit>
{
    public async Task<Unit> Handle(CancelPurchaseOrderCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetManagerPharmacyIdAsync(ct);

        // Loaded with its lines: Cancel() checks whether anything has been received.
        var order = await ctx.LoadOwnOrderForChangeAsync(request.Id, pharmacyId, ct);

        // The entity decides whether cancelling is allowed in the current status (MarketDomainException → 409).
        order.Cancel();

        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
