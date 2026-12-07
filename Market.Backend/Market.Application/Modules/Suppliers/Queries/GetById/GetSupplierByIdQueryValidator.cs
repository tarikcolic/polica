namespace Market.Application.Modules.Suppliers.Queries.GetById;

/// <summary>
/// Polica (#9): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetSupplierByIdQueryValidator : AbstractValidator<GetSupplierByIdQuery>
{
    public GetSupplierByIdQueryValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
