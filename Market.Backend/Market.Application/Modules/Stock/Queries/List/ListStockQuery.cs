namespace Market.Application.Modules.Stock.Queries.List;

/// <summary>
/// Polica (#14): GET api/stock?search=parac&amp;expiryTo=2027-03-31&amp;alertLevel=2&amp;includeZeroQuantity=false
/// &amp;pharmacyId=1&amp;sortBy=ExpiryDate&amp;sortDescending=false&amp;paging.page=1&amp;paging.pageSize=10.
/// One page of the stock overview: every batch on the shelves of a pharmacy, one row per stock item.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional (null / false = not applied).
/// Scoping (issue #14): a manager or pharmacist always sees only their own pharmacy; the administrator sees the whole
/// chain and may narrow it with <see cref="PharmacyId"/> (StockAccess.GetVisiblePharmacyIdAsync).
/// </remarks>
public sealed class ListStockQuery : BasePagedQuery<ListStockQueryDto>
{
    /// <summary>
    /// Optional search text. A row matches when the medication NAME CONTAINS it ("parac" → Paracetamol), the ATC code
    /// STARTS WITH it ("N02" → every analgesic, as in the catalog search of #10), or the LOT NUMBER STARTS WITH it
    /// ("A12" → lot A123; the pharmacist reads it from the box in hand, e.g. before a write-off).
    /// </summary>
    public string? Search { get; init; }

    /// <summary>
    /// Optional: only batches that expire ON OR BEFORE this day ("yyyy-MM-dd"), e.g. "everything that expires by the end
    /// of March". Inclusive, so the chosen day itself is part of the result.
    /// </summary>
    public DateOnly? ExpiryTo { get; init; }

    /// <summary>
    /// Optional: only batches that have this alert level TODAY, with the thresholds from Settings (#11). In the URL as a
    /// number (alertLevel=2) or a name (alertLevel=Second).
    /// </summary>
    public ExpiryAlertLevel? AlertLevel { get; init; }

    /// <summary>
    /// false (default): only batches with packs on the shelf (Quantity &gt; 0). true: also stock items that went down to 0
    /// (a stock item is never deleted, #13), e.g. to see where a lot used to be.
    /// </summary>
    public bool IncludeZeroQuantity { get; init; }

    /// <summary>Optional, administrator only: only this pharmacy. Ignored for a manager or pharmacist (always their own).</summary>
    public int? PharmacyId { get; init; }

    /// <summary>Sort column; ExpiryDate (most urgent first) when not sent.</summary>
    public StockSortBy SortBy { get; init; } = StockSortBy.ExpiryDate;

    /// <summary>true = descending; false (default) = ascending.</summary>
    public bool SortDescending { get; init; }
}
