namespace Market.Application.Modules.PurchaseOrders.Queries.GetById;

/// <summary>
/// Polica (#12): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetPurchaseOrderByIdQueryValidator : AbstractValidator<GetPurchaseOrderByIdQuery>
{
    public GetPurchaseOrderByIdQueryValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
