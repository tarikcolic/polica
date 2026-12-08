namespace Market.Application.Modules.PurchaseOrders.Queries.GetById;

/// <summary>
/// Polica (#12): GET api/purchase-orders/{id}. One order with its lines, for the detail page and the edit form.
/// </summary>
public sealed class GetPurchaseOrderByIdQuery : IRequest<GetPurchaseOrderByIdQueryDto>
{
    public required int Id { get; init; }
}
