namespace Market.Application.Modules.WriteOffs.Queries.Source;

/// <summary>
/// Polica (#20): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetWriteOffSourceQueryValidator : AbstractValidator<GetWriteOffSourceQuery>
{
    public GetWriteOffSourceQueryValidator()
    {
        RuleFor(x => x.StockItemId).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
