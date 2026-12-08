namespace Market.Application.Modules.PurchaseOrders.Queries.List;

/// <summary>
/// Polica (#12): one row of the purchase order list. A DTO, so the API never returns the entity itself.
/// </summary>
public sealed class ListPurchaseOrdersQueryDto
{
    public required int Id { get; init; }

    /// <summary>e.g. "PO-2026-00042".</summary>
    public required string Number { get; init; }

    /// <summary>Sent as a number (1 = Draft ... 5 = Cancelled); the list shows it as a colored badge.</summary>
    public required PurchaseOrderStatus Status { get; init; }

    /// <summary>"AP-01 Apoteka Centar": shown in the administrator's list, which covers the whole chain.</summary>
    public required string PharmacyName { get; init; }

    public required string SupplierName { get; init; }

    /// <summary>When the draft was created (UTC).</summary>
    public required DateTime CreatedAtUtc { get; init; }

    /// <summary>When it was sent (UTC); null for a draft.</summary>
    public required DateTime? OrderedAt { get; init; }

    /// <summary>Expected delivery day ("yyyy-MM-dd" in JSON).</summary>
    public required DateOnly ExpectedAt { get; init; }

    /// <summary>Number of lines (a COUNT subquery in SQL, the lines themselves are not loaded).</summary>
    public required int ItemCount { get; init; }
}
