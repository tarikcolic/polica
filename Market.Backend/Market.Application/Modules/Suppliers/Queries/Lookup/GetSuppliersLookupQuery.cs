namespace Market.Application.Modules.Suppliers.Queries.Lookup;

/// <summary>
/// Polica (#9): GET api/suppliers/lookup. The ACTIVE suppliers as (Id, Name, TaxNumber), sorted by name, for dropdowns.
/// </summary>
/// <remarks>
/// Business rule of #9: an inactive supplier is not offered in the purchase order form (#12). Every dropdown that
/// picks a supplier uses this one query, so the rule is in one place. Not paged: a chain works with tens of suppliers.
/// </remarks>
public sealed class GetSuppliersLookupQuery : IRequest<List<SupplierLookupQueryDto>>
{
}
