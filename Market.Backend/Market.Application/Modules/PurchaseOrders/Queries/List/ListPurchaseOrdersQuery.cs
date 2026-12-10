namespace Market.Application.Modules.PurchaseOrders.Queries.List;

/// <summary>
/// Polica (#12): GET api/purchase-orders?status=2&amp;supplierId=1&amp;createdFrom=2026-12-01&amp;createdTo=2026-12-31
/// &amp;paging.page=1&amp;paging.pageSize=10. One page of purchase orders, newest first.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional (null = not applied).
/// Scoping (issue #12): a manager always sees only their own pharmacy; the administrator sees the whole chain
/// (read-only) and may narrow it with <see cref="PharmacyId"/>.
/// </remarks>
public sealed class ListPurchaseOrdersQuery : BasePagedQuery<ListPurchaseOrdersQueryDto>
{
    /// <summary>Optional: only this status. In the URL as a number (status=2) or a name (status=Sent).</summary>
    public PurchaseOrderStatus? Status { get; init; }

    /// <summary>
    /// Polica (#21): optional, true = only OPEN orders: sent to the supplier and not fully received (Sent or
    /// PartiallyReceived), the "Otvorene narudžbe" card of the dashboard. Applied together with <see cref="Status"/> when
    /// both are given (then the result is that status, if it is an open one).
    /// </summary>
    public bool? Open { get; init; }

    /// <summary>Optional: only orders to this supplier.</summary>
    public int? SupplierId { get; init; }

    /// <summary>Optional, administrator only: only this pharmacy. Ignored for a manager (always their own).</summary>
    public int? PharmacyId { get; init; }

    /// <summary>
    /// Optional: created on this day or later (a calendar day in Sarajevo, "yyyy-MM-dd"). The CREATION date is used,
    /// not OrderedAt, because every order has one, drafts included.
    /// </summary>
    public DateOnly? CreatedFrom { get; init; }

    /// <summary>Optional: created on this day or earlier (inclusive).</summary>
    public DateOnly? CreatedTo { get; init; }
}
