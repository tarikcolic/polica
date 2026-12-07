namespace Market.Application.Modules.Medications.Queries.List;

/// <summary>
/// Polica (#10): one row of the catalog table. A DTO, so the API never returns the entity itself.
/// </summary>
public sealed class ListMedicationsQueryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string AtcCode { get; init; }
    public required string Strength { get; init; }
    public required int PackSize { get; init; }

    /// <summary>Shown as the "Na recept" badge.</summary>
    public required bool IsPrescriptionOnly { get; init; }

    public required int MinStockLevel { get; init; }

    /// <summary>Joined from Manufacturers / DosageForms, so the table needs no second request.</summary>
    public required string ManufacturerName { get; init; }
    public required string DosageFormName { get; init; }

    public required bool IsActive { get; init; }
}
