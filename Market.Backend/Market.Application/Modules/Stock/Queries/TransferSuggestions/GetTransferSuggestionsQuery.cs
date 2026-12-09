namespace Market.Application.Modules.Stock.Queries.TransferSuggestions;

/// <summary>
/// Polica (#17): GET api/stock/{id}/transfer-suggestions. For one stock item (a batch in the source pharmacy), the
/// other active pharmacies that sell its medication fastest: at most five, highest consumption first.
/// </summary>
/// <remarks>
/// Step 5 of the main flow (#3). Shown in the suggestion panel: on an expiry alert row (#16) and in step 2 of the
/// transfer stepper (#18). Only the manager of the source pharmacy and the administrator may ask (the handler checks it).
/// </remarks>
public sealed class GetTransferSuggestionsQuery : IRequest<GetTransferSuggestionsQueryDto>
{
    /// <summary>The stock item to move: from the route.</summary>
    public required int StockItemId { get; init; }
}
