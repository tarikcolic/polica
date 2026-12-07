using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Commands.Create;

/// <summary>
/// Polica (#10): request body of POST api/medications. Adds a medication to the catalog and returns its new Id.
/// </summary>
/// <remarks>
/// MediatR runs <see cref="CreateMedicationCommandValidator"/> first (format), then
/// <see cref="CreateMedicationCommandHandler"/> (existing manufacturer and dosage form, no duplicate).
/// There is no IsActive here: a new medication is always active; only the activate/deactivate endpoints change it.
/// </remarks>
public sealed class CreateMedicationCommand : IRequest<int>, IMedicationFields
{
    /// <summary>Required; max 150.</summary>
    public required string Name { get; set; }

    /// <summary>ATC code, e.g. "N02BE01"; stored in uppercase.</summary>
    public required string AtcCode { get; set; }

    /// <summary>Required; max 50, e.g. "500 mg".</summary>
    public required string Strength { get; set; }

    /// <summary>Units per pack; greater than 0.</summary>
    public required int PackSize { get; set; }

    public required bool IsPrescriptionOnly { get; set; }

    /// <summary>Minimum stock per pharmacy, in packs; 0 or more.</summary>
    public required int MinStockLevel { get; set; }

    public required int ManufacturerId { get; set; }

    public required int DosageFormId { get; set; }
}
