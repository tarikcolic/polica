namespace Market.Application.Modules.PurchaseOrders.Commands.Cancel;

/// <summary>
/// Polica (#12): POST api/purchase-orders/{id}/cancel (no body). Transition Draft → Cancelled, or Sent → Cancelled
/// while nothing has been received.
/// </summary>
public sealed class CancelPurchaseOrderCommand : IRequest<Unit>
{
    public required int Id { get; init; }
}
