namespace Market.Application.Modules.Stock.Queries.List;

/// <summary>
/// Polica (#14): one row of the stock overview = one stock item (one batch in one pharmacy).
/// A DTO, so the API never returns the entities themselves.
/// </summary>
/// <remarks>
/// Every property except <see cref="DaysLeft"/> and <see cref="AlertLevel"/> is read by the ONE SQL query of the page
/// (a projection with Select, see ListStockQueryHandler). Those two depend on "today" and on the Settings thresholds,
/// so the handler fills them in memory after the query, for the rows of this page only; that is why they have a
/// setter and are not <c>required</c>.
/// </remarks>
public sealed class ListStockQueryDto
{
    /// <summary>StockItem Id: the row the shelf location dialog changes (PUT api/stock/{id}/shelf-location).</summary>
    public required int Id { get; init; }

    /// <summary>The pharmacy holding the packs; the column is shown to the administrator, who sees the whole chain.</summary>
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Centar": code and name, as in the purchase order list.</summary>
    public required string PharmacyName { get; init; }

    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }

    /// <summary>"500 mg", shown next to the name: the same medication comes in several strengths.</summary>
    public required string MedicationStrength { get; init; }

    public required string AtcCode { get; init; }

    /// <summary>Lot number of the batch, e.g. "A123".</summary>
    public required string LotNumber { get; init; }

    /// <summary>Expiry day of the batch (sent as "yyyy-MM-dd").</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Packs on the shelf.</summary>
    public required int Quantity { get; init; }

    /// <summary>Weighted average purchase cost per pack in KM (4 decimals, #13).</summary>
    public required decimal AverageUnitCost { get; init; }

    /// <summary>Value of the row in KM = Quantity × AverageUnitCost; computed by SQL, so the list can be sorted by it.</summary>
    public required decimal Value { get; init; }

    /// <summary>Where the packs are kept, e.g. "Regal B3"; null = not set.</summary>
    public required string? ShelfLocation { get; init; }

    /// <summary>
    /// Days until expiry: 0 = expires today, negative = already expired. Filled by the handler with
    /// ExpiryAlertRules.DaysLeft (Domain) after the query.
    /// </summary>
    public int DaysLeft { get; set; }

    /// <summary>
    /// First / Second / Expired, or null = no warning yet. Filled by the handler with ExpiryAlertRules.GetLevel and the
    /// thresholds from Settings (#11); the badge colour in Angular follows this value, so it always matches Settings.
    /// </summary>
    public ExpiryAlertLevel? AlertLevel { get; set; }
}
