namespace Market.Application.Modules.Stock.Queries.TransferSuggestions;

/// <summary>
/// Polica (#17): rejects a non-positive Id with 400 before the database is queried (as GetDispenseByIdQueryValidator).
/// </summary>
public sealed class GetTransferSuggestionsQueryValidator : AbstractValidator<GetTransferSuggestionsQuery>
{
    public GetTransferSuggestionsQueryValidator()
    {
        RuleFor(x => x.StockItemId).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
