namespace Market.Application.Modules.Medications.Queries.GetById;

/// <summary>
/// Polica (#10): one medication for the edit page (the Ids for the dropdowns, the names for display).
/// </summary>
public sealed class GetMedicationByIdQueryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string AtcCode { get; init; }
    public required string Strength { get; init; }
    public required int PackSize { get; init; }
    public required bool IsPrescriptionOnly { get; init; }
    public required int MinStockLevel { get; init; }
    public required int ManufacturerId { get; init; }
    public required string ManufacturerName { get; init; }
    public required int DosageFormId { get; init; }
    public required string DosageFormName { get; init; }
    public required bool IsActive { get; init; }
}
