namespace Market.Application.Modules.Dispensing.Queries.GetById;

/// <summary>
/// Polica (#15): one dispense with its rows (master-detail), for the detail page.
/// </summary>
public sealed class GetDispenseByIdQueryDto
{
    public required int Id { get; init; }

    /// <summary>e.g. "DSP-2026-00017".</summary>
    public required string Number { get; init; }

    public required DispenseType Type { get; init; }
    public required string? PrescriptionNumber { get; init; }

    /// <summary>UTC.</summary>
    public required DateTime DispensedAt { get; init; }

    public required int PharmacyId { get; init; }

    /// <summary>"AP-01 Apoteka Centar".</summary>
    public required string PharmacyName { get; init; }

    /// <summary>"Firstname Lastname" of the user who dispensed.</summary>
    public required string PharmacistName { get; init; }

    /// <summary>
    /// Purchase value of everything dispensed, in KM: Σ Quantity × UnitCostSnapshot of the rows (the cost of goods
    /// that left the shelf, not a sale price; Polica has no sale prices).
    /// </summary>
    public required decimal TotalCost { get; init; }

    /// <summary>One row per batch used, grouped by medication, earliest expiry first within a medication.</summary>
    public required List<GetDispenseByIdQueryItemDto> Items { get; init; }
}

/// <summary>
/// Polica (#15): one row of a dispense: which lot of which medication, how many packs, at what cost.
/// </summary>
public sealed class GetDispenseByIdQueryItemDto
{
    public required int Id { get; init; }
    public required int MedicationId { get; init; }
    public required string MedicationName { get; init; }
    public required string MedicationStrength { get; init; }
    public required string AtcCode { get; init; }
    public required string LotNumber { get; init; }

    /// <summary>"yyyy-MM-dd".</summary>
    public required DateOnly ExpiryDate { get; init; }

    public required int Quantity { get; init; }

    /// <summary>The stock item's average cost per pack at the moment of dispensing (KM, 4 decimals).</summary>
    public required decimal UnitCostSnapshot { get; init; }

    /// <summary>Quantity × UnitCostSnapshot, computed by SQL.</summary>
    public required decimal LineCost { get; init; }
}
