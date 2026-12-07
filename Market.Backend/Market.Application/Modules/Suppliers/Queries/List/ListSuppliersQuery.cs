namespace Market.Application.Modules.Suppliers.Queries.List;

/// <summary>
/// Polica (#9): GET api/suppliers?search=...&amp;cityId=1&amp;isActive=true&amp;paging.page=1&amp;paging.pageSize=10.
/// One page of suppliers for the supplier screen.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional: a filter that is not sent (null) is not applied.
/// </remarks>
public sealed class ListSuppliersQuery : BasePagedQuery<ListSuppliersQueryDto>
{
    /// <summary>Optional: part of the name or of the JIB, e.g. "medica" or "4200".</summary>
    public string? Search { get; init; }

    /// <summary>Optional: only suppliers in this city.</summary>
    public int? CityId { get; init; }

    /// <summary>Optional: true = only active, false = only inactive, null = all.</summary>
    public bool? IsActive { get; init; }
}
