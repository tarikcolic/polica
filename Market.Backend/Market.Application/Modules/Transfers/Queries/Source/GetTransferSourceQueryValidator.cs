namespace Market.Application.Modules.Transfers.Queries.Source;

/// <summary>
/// Polica (#18): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class GetTransferSourceQueryValidator : AbstractValidator<GetTransferSourceQuery>
{
    public GetTransferSourceQueryValidator()
    {
        RuleFor(x => x.StockItemId).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
