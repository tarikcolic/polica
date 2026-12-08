using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Update;

/// <summary>
/// Polica (#12): request body of PUT api/purchase-orders/{id}. Replaces the header and the lines of a DRAFT.
/// </summary>
/// <remarks>
/// The body carries the complete new state (all lines), not a list of changes: the entity compares it with the stored
/// lines and removes, updates or adds lines (PurchaseOrderEntity.SyncLines). A sent order is rejected with 409.
/// </remarks>
public sealed class UpdatePurchaseOrderCommand : IRequest<Unit>, IPurchaseOrderFields
{
    /// <summary>
    /// Taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger, and the
    /// controller sets it (command.Id = id) before sending the command (same pattern as UpdateSupplierCommand).
    /// </summary>
    [JsonIgnore]
    public int Id { get; set; }

    /// <summary>An active supplier (handler).</summary>
    public required int SupplierId { get; init; }

    /// <summary>Expected delivery day, today or later.</summary>
    public DateOnly? ExpectedAt { get; init; }

    /// <summary>Optional, max 500.</summary>
    public string? Note { get; init; }

    /// <summary>The complete list of lines after the edit: 1 to 100, each medication once.</summary>
    public required List<PurchaseOrderItemInput> Items { get; init; }
}
