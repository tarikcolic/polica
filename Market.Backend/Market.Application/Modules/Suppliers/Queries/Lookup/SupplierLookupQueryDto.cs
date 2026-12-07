namespace Market.Application.Modules.Suppliers.Queries.Lookup;

/// <summary>
/// Polica (#9): one dropdown option. The JIB is included so two suppliers with similar names can be told apart.
/// </summary>
public sealed class SupplierLookupQueryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string TaxNumber { get; init; }
}
