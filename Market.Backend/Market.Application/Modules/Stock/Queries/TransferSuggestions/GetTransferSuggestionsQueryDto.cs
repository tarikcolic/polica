namespace Market.Application.Modules.Stock.Queries.TransferSuggestions;

/// <summary>
/// Polica (#17): the answer of GET api/stock/{id}/transfer-suggestions: the batch to move (so the panel can say what it
/// is about) and the suggested destination pharmacies.
/// </summary>
/// <remarks>
/// The header fields describe the SOURCE stock item; <see cref="Suggestions"/> holds the other pharmacies, at most
/// five, highest consumption first. An empty list means no other active pharmacy dispensed this medication in the last
/// <see cref="LookbackDays"/> days ("Nema potražnje u drugim apotekama").
/// </remarks>
public sealed class GetTransferSuggestionsQueryDto
{
    public required int StockItemId { get; init; }

    /// <summary>The source pharmacy (where the batch is now).</summary>
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string PharmacyName { get; init; }

    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required DateOnly ExpiryDate { get; init; }

    /// <summary>Days until expiry today (0 = today, negative = expired); a transfer needs more than 0 (#18).</summary>
    public required int DaysUntilExpiry { get; init; }

    /// <summary>Packs of this batch on the source shelf now: the default "quantity to move" of the panel.</summary>
    public required int Quantity { get; init; }

    /// <summary>
    /// TransferSuggestionLookbackDays from Settings (#11) used for this answer, e.g. 30: the panel's column header says
    /// "Potrošnja (30 dana)".
    /// </summary>
    public required int LookbackDays { get; init; }

    /// <summary>The suggested destinations, highest consumption first; empty = no demand elsewhere.</summary>
    public required IReadOnlyList<GetTransferSuggestionsQueryItemDto> Suggestions { get; init; }
}

/// <summary>
/// Polica (#17): one suggested destination pharmacy. The first three values come from the one SQL query (GROUP BY);
/// <see cref="EstimatedSellThrough"/> is computed from them (TransferSuggestionRules).
/// </summary>
public sealed class GetTransferSuggestionsQueryItemDto
{
    public required int PharmacyId { get; init; }

    /// <summary>"AP-03 Apoteka Ilidža".</summary>
    public required string PharmacyName { get; init; }

    /// <summary>Packs of this medication the pharmacy dispensed in the last LookbackDays days (any batch); more than 0.</summary>
    public required int Consumption { get; init; }

    /// <summary>
    /// Usable packs of this medication the pharmacy holds now: the sum over its batches that are not expired and not
    /// recalled (the same rule as the low stock list, #14). 0 when it has none.
    /// </summary>
    public required int CurrentStock { get; init; }

    /// <summary>
    /// Packs it is expected to sell before the source batch expires: Consumption / LookbackDays * DaysUntilExpiry,
    /// rounded down (0 for an expired batch). The panel marks the row when this is at least the quantity to move.
    /// </summary>
    public required int EstimatedSellThrough { get; init; }
}
