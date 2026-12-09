namespace Market.Application.Modules.Stock.Queries.List;

/// <summary>
/// Polica (#14): the columns the stock overview can be sorted by (?sortBy=ExpiryDate, ?sortBy=Medication, …; ASP.NET
/// Core reads an enum from the query string by name, ignoring letter case, or by number).
/// </summary>
/// <remarks>
/// An enum instead of a free-text column name (as MedicationSortBy in #10): the client can only pick from these values,
/// anything else is a 400 from model binding. "Days left" is not a separate option: it is the same order as the expiry
/// date (fewer days left = earlier expiry).
/// </remarks>
public enum StockSortBy
{
    /// <summary>By expiry date (= days left). The default, ascending: the most urgent batch is on top, as in FEFO (#15).</summary>
    ExpiryDate = 1,

    /// <summary>Alphabetically by medication name (then strength), so all batches of one medication are together.</summary>
    Medication = 2,

    /// <summary>By the number of packs on the shelf.</summary>
    Quantity = 3,

    /// <summary>By value in KM (quantity × average cost): where the most money is tied up.</summary>
    Value = 4
}
