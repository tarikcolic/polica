namespace Market.Application.Modules.PurchaseOrders.Commands.Send;

/// <summary>
/// Polica (#12): POST api/purchase-orders/{id}/send (no body). Transition Draft → Sent.
/// </summary>
public sealed class SendPurchaseOrderCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
