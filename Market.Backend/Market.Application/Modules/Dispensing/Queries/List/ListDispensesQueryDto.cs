namespace Market.Application.Modules.Dispensing.Queries.List;

/// <summary>
/// Polica (#15): one row of the dispense history. A DTO, so the API never returns the entity itself.
/// </summary>
public sealed class ListDispensesQueryDto
{
    public required int Id { get; init; }

    /// <summary>e.g. "DSP-2026-00017".</summary>
    public required string Number { get; init; }

    /// <summary>Sent as a number (1 = Prescription, 2 = OverTheCounter); the list shows it as a badge.</summary>
    public required DispenseType Type { get; init; }

    /// <summary>Only for a prescription; null over the counter.</summary>
    public required string? PrescriptionNumber { get; init; }

    /// <summary>When it was dispensed (UTC; the page shows it in Sarajevo time).</summary>
    public required DateTime DispensedAt { get; init; }

    /// <summary>"AP-01 Apoteka Centar": shown to the administrator, whose list covers the whole chain.</summary>
    public required string PharmacyName { get; init; }

    /// <summary>"Firstname Lastname" of the user who dispensed.</summary>
    public required string PharmacistName { get; init; }

    /// <summary>
    /// How many different medications were dispensed (a COUNT(DISTINCT) subquery). Not the number of rows: one
    /// medication taken from two lots is two rows but one medication for the patient.
    /// </summary>
    public required int MedicationCount { get; init; }

    /// <summary>All packs of the dispense (a SUM subquery).</summary>
    public required int TotalQuantity { get; init; }
}
