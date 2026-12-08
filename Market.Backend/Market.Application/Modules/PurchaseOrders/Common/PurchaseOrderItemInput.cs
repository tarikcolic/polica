namespace Market.Application.Modules.PurchaseOrders.Common;

/// <summary>
/// Polica (#12): one line in the body of POST/PUT api/purchase-orders, e.g. <c>{ "medicationId": 3, "orderedQuantity": 20 }</c>.
/// </summary>
/// <remarks>
/// There is no line Id: the order's lines are matched by MEDICATION (PurchaseOrderEntity.SyncLines), because a
/// medication appears at most once per order. The handler turns these inputs into Domain values (PurchaseOrderLine)
/// with <see cref="PurchaseOrderRuleChecks.ToLines"/>.
/// </remarks>
public sealed class PurchaseOrderItemInput
{
    /// <summary>An active medication from the catalog (#10); picked in the form's autocomplete.</summary>
    public required int MedicationId { get; init; }

    /// <summary>Packs to order: 1 to 100 000.</summary>
    public required int OrderedQuantity { get; init; }
}
