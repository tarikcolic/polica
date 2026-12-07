namespace Market.Application.Modules.Suppliers.Queries.GetById;

/// <summary>
/// Polica (#9): one supplier for the edit page (CityId for the dropdown, CityName for display).
/// </summary>
public sealed class GetSupplierByIdQueryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string TaxNumber { get; init; }
    public required string Email { get; init; }
    public required string Phone { get; init; }
    public required string Address { get; init; }
    public required int CityId { get; init; }
    public required string CityName { get; init; }
    public required bool IsActive { get; init; }
}
