namespace Market.Application.Modules.Employees.Queries.GetById;

/// <summary>
/// Polica (#8): one employee for the edit page. No password hash, no tokens.
/// </summary>
public sealed class GetEmployeeByIdQueryDto
{
    public required int Id { get; init; }
    public required string Firstname { get; init; }
    public required string Lastname { get; init; }
    public required string Email { get; init; }
    public required UserRole Role { get; init; }

    /// <summary>null for an administrator.</summary>
    public int? PharmacyId { get; init; }

    /// <summary>
    /// Code, name and state of the employee's pharmacy. The edit form needs them when that pharmacy has been
    /// deactivated: the dropdown (GET api/pharmacies/lookup) offers only active pharmacies, so the form adds the
    /// current one as an extra option instead of showing an empty field.
    /// </summary>
    public string? PharmacyCode { get; init; }
    public string? PharmacyName { get; init; }
    public bool? PharmacyIsActive { get; init; }

    /// <summary>The starter's IsEnabled column.</summary>
    public required bool IsActive { get; init; }
}
