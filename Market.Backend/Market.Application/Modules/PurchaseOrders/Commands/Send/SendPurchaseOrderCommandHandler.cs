using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Send;

/// <summary>
/// Polica (#12): sends a draft purchase order to the supplier (Draft → Sent). From now on the order cannot be edited,
/// and in #13 the pharmacist can receive goods against it.
/// </summary>
/// <remarks>
/// Sending by email or PDF is out of scope (issue #12); "sent" means the manager has passed it to the supplier and
/// Polica now expects the goods.
/// </remarks>
public sealed class SendPurchaseOrderCommandHandler(IAppDbContext ctx, IAppCurrentUser currentUser, TimeProvider timeProvider)
    : IRequestHandler<SendPurchaseOrderCommand, Unit>
{
    public async Task<Unit> Handle(SendPurchaseOrderCommand request, CancellationToken ct)
    {
        var pharmacyId = await currentUser.GetManagerPharmacyIdAsync(ct);
        var order = await ctx.LoadOwnOrderForChangeAsync(request.Id, pharmacyId, ct);

        // The administrator may have deactivated the supplier or a medication since the draft was saved → 409.
        await ctx.EnsureSupplierAndMedicationsActiveAsync(order, ct);

        // The transition itself: the entity checks "only from Draft", "has lines" and "ExpectedAt >= today"
        // (MarketDomainException → 409) and sets Status = Sent and OrderedAt.
        // GetUtcNow() for the timestamp (stored in UTC), GetToday() for the calendar rule (Sarajevo's day).
        order.Send(timeProvider.GetUtcNow().UtcDateTime, timeProvider.GetToday());

        await ctx.SaveChangesAsync(ct);

        return Unit.Value;
    }
}
