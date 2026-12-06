namespace Market.Application.Modules.Employees.Queries.List;

/// <summary>
/// Polica (#8): GET api/employees?search=...&amp;role=2&amp;pharmacyId=1&amp;isActive=true&amp;paging.page=1&amp;paging.pageSize=10.
/// One page of employees for the administrator's employee screen.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional: a filter that is not sent (null) is not applied.
/// The controller binds it from the query string ([FromQuery]); the role may be sent as a number (2) or a name (Manager).
/// </remarks>
public sealed class ListEmployeesQuery : BasePagedQuery<ListEmployeesQueryDto>
{
    /// <summary>Optional: part of the first name, last name, "first last" or email, e.g. "amra" or "@polica".</summary>
    public string? Search { get; init; }

    /// <summary>Optional: only users with this role.</summary>
    public UserRole? Role { get; init; }

    /// <summary>Optional: only employees of this pharmacy.</summary>
    public int? PharmacyId { get; init; }

    /// <summary>Optional: true = only active (IsEnabled), false = only inactive, null = all.</summary>
    public bool? IsActive { get; init; }
}
