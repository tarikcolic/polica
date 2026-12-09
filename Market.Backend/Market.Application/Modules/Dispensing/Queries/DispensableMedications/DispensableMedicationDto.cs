namespace Market.Application.Modules.Dispensing.Queries.DispensableMedications;

/// <summary>
/// Polica (#15): one autocomplete option of a dispense line, e.g. "Paracetamol 500 mg (N02BE01) · dostupno 12".
/// </summary>
public sealed class DispensableMedicationDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Strength { get; init; }
    public required string AtcCode { get; init; }

    /// <summary>Rp. badge in the option; the form requires type Prescription when a line has it.</summary>
    public required bool IsPrescriptionOnly { get; init; }

    /// <summary>
    /// Usable packs in the user's pharmacy (sum over its non-expired, not recalled batches), always more than 0.
    /// Shown as "Dostupno: N" next to the line; the form does not let the quantity go above it.
    /// </summary>
    public required int AvailableQuantity { get; init; }
}
