namespace Market.Application.Modules.Transfers.Queries.List;

/// <summary>
/// Polica (#18): GET api/transfers?direction=2&amp;status=1&amp;paging.page=1&amp;paging.pageSize=10. One page of transfers,
/// newest request first.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional (null = not applied).
/// Scoping, like the purchase orders (#12): a manager or pharmacist always sees only transfers of their OWN pharmacy (as
/// the source or the destination); the administrator sees the whole chain (read-only) and may narrow it with
/// <see cref="PharmacyId"/>.
/// </remarks>
public sealed class ListStockTransfersQuery : BasePagedQuery<ListStockTransfersQueryDto>
{
    /// <summary>
    /// Optional: Outgoing (the pharmacy is the source) or Incoming (the destination); null = both. Applies to the user's
    /// own pharmacy, or for the administrator to the chosen <see cref="PharmacyId"/> (without one, it is ignored).
    /// </summary>
    public TransferDirection? Direction { get; init; }

    /// <summary>Optional: only this status (a number, status=1, or a name, status=Requested).</summary>
    public StockTransferStatus? Status { get; init; }

    /// <summary>
    /// Polica (#21): optional, true = only transfers IN PROGRESS: Requested, Approved or Shipped (started and not
    /// ended), the "Transferi u toku" card of the dashboard.
    /// </summary>
    public bool? InProgress { get; init; }

    /// <summary>Optional, administrator only: only transfers from or to this pharmacy. Ignored for staff (always their own).</summary>
    public int? PharmacyId { get; init; }
}
