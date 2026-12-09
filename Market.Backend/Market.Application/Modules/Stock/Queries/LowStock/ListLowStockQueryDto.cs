namespace Market.Application.Modules.Stock.Queries.LowStock;

/// <summary>
/// Polica (#14): one row of the low stock tab = one medication in one pharmacy that has fewer usable packs than its
/// minimum.
/// </summary>
public sealed class ListLowStockQueryDto
{
    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Centar"; the column is shown to the administrator.</summary>
    public required string PharmacyName { get; init; }

    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string AtcCode { get; init; }

    /// <summary>
    /// Packs the pharmacy can still dispense: the sum over its batches of this medication that are NOT expired
    /// (days left &gt; 0) and not recalled. 0 when it has none at all.
    /// </summary>
    public required int AvailableQuantity { get; init; }

    /// <summary>Minimum from the medication catalog (#10), the same for every pharmacy.</summary>
    public required int MinStockLevel { get; init; }

    /// <summary>How many packs are missing to reach the minimum (MinStockLevel − AvailableQuantity, always &gt; 0 here).</summary>
    public required int Shortage { get; init; }
}
