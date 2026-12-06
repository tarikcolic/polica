namespace Market.Application.Modules.Employees.Queries.List;

/// <summary>
/// Polica (#8): one row of the employees table. A DTO: the API never returns MarketUserEntity, which also holds the
/// password hash, the token version and the refresh tokens.
/// </summary>
public sealed class ListEmployeesQueryDto
{
    public required int Id { get; init; }
    public required string Firstname { get; init; }
    public required string Lastname { get; init; }
    public required string Email { get; init; }

    /// <summary>One role, computed in SQL from the three starter flags (see the handler).</summary>
    public required UserRole Role { get; init; }

    /// <summary>null for an administrator.</summary>
    public int? PharmacyId { get; init; }

    /// <summary>Code and name of the pharmacy (LEFT JOIN on Pharmacies), so the table needs no second request.</summary>
    public string? PharmacyCode { get; init; }
    public string? PharmacyName { get; init; }

    /// <summary>The starter's IsEnabled column, named "active" on the employee screen.</summary>
    public required bool IsActive { get; init; }
}
