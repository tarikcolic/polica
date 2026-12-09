namespace Market.Application.Modules.Stock.Queries.LowStock;

/// <summary>
/// Polica (#14): GET api/stock/low-stock?search=parac&amp;pharmacyId=1&amp;paging.page=1&amp;paging.pageSize=10.
/// The "Niska zaliha" tab of the stock overview: medications whose total non-expired quantity in a pharmacy is below
/// their MinStockLevel (#10), i.e. what should be ordered (#12).
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Scoping as in <see cref="Queries.List.ListStockQuery"/>: a manager or pharmacist
/// always sees their own pharmacy; the administrator the whole chain (one row per pharmacy and medication) or one
/// pharmacy chosen with <see cref="PharmacyId"/>.
/// </remarks>
public sealed class ListLowStockQuery : BasePagedQuery<ListLowStockQueryDto>
{
    /// <summary>Optional: medication name contains it, or ATC code starts with it (as in the catalog search, #10).</summary>
    public string? Search { get; init; }

    /// <summary>Optional, administrator only: only this pharmacy. Ignored for a manager or pharmacist.</summary>
    public int? PharmacyId { get; init; }
}
