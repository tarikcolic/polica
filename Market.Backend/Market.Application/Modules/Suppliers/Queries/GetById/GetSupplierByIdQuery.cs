namespace Market.Application.Modules.Suppliers.Queries.GetById;

/// <summary>
/// Polica (#9): GET api/suppliers/{id}. Loads one supplier, e.g. to fill the edit page.
/// </summary>
public sealed class GetSupplierByIdQuery : IRequest<GetSupplierByIdQueryDto>
{
    public required int Id { get; init; }
}
