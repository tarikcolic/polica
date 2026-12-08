using Market.Application.Modules.PurchaseOrders.Common;

namespace Market.Application.Modules.PurchaseOrders.Commands.Create;

/// <summary>
/// Polica (#12): request body of POST api/purchase-orders. Creates a DRAFT purchase order for the manager's own
/// pharmacy and returns its new Id.
/// </summary>
/// <remarks>
/// There is no PharmacyId and no Number in the body: the pharmacy is the manager's own (read from the database) and
/// the number comes from the sequence. A client therefore cannot order for another pharmacy or pick a number.
/// MediatR runs <see cref="CreatePurchaseOrderCommandValidator"/> first, then <see cref="CreatePurchaseOrderCommandHandler"/>.
/// </remarks>
public sealed class CreatePurchaseOrderCommand : IRequest<int>, IPurchaseOrderFields
{
    /// <summary>An active supplier (handler).</summary>
    public required int SupplierId { get; init; }

    /// <summary>Expected delivery day, today or later.</summary>
    public DateOnly? ExpectedAt { get; init; }

    /// <summary>Optional, max 500.</summary>
    public string? Note { get; init; }

    /// <summary>1 to 100 lines, each medication once.</summary>
    public required List<PurchaseOrderItemInput> Items { get; init; }
}
