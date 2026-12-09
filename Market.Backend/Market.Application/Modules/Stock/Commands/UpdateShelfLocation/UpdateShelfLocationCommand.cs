namespace Market.Application.Modules.Stock.Commands.UpdateShelfLocation;

/// <summary>
/// Polica (#14): request body of PUT api/stock/{id}/shelf-location, e.g. <c>{ "shelfLocation": "Regal B3" }</c>.
/// Sets or clears where the packs of one stock item are kept (the "Uredi lokaciju" dialog of the stock overview).
/// </summary>
public sealed class UpdateShelfLocationCommand : IRequest<Unit>
{
    /// <summary>
    /// StockItem Id, taken from the route ({id}), not from the body: [JsonIgnore] hides it from the JSON and Swagger,
    /// and the controller sets it before sending the command.
    /// </summary>
    [JsonIgnore]
    public int StockItemId { get; set; }

    /// <summary>Optional; max 50 after trimming. Null or empty clears the location.</summary>
    public string? ShelfLocation { get; init; }
}
