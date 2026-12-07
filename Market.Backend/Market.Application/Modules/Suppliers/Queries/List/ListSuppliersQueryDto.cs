namespace Market.Application.Modules.Suppliers.Queries.List;

/// <summary>
/// Polica (#9): one row of the suppliers table. A DTO, so the API never returns the entity itself.
/// </summary>
public sealed class ListSuppliersQueryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string TaxNumber { get; init; }
    public required string Email { get; init; }
    public required string Phone { get; init; }

    /// <summary>Name of the city (joined from Cities), so the table does not need a second request.</summary>
    public required string CityName { get; init; }

    public required bool IsActive { get; init; }
}
