namespace Market.Application.Modules.Medications.Common;

/// <summary>
/// Polica (#10): the fields that CreateMedicationCommand and UpdateMedicationCommand have in common.
/// </summary>
/// <remarks>
/// Same idea as IEmployeeFields (#8) and ISupplierFields (#9): <see cref="MedicationFieldsValidator"/> validates this
/// interface once, and both command validators pull the rules in with Include(...).
/// </remarks>
public interface IMedicationFields
{
    string Name { get; }

    /// <summary>ATC code, level 5, e.g. "N02BE01" (any letter case; stored in uppercase).</summary>
    string AtcCode { get; }

    string Strength { get; }
    int PackSize { get; }
    bool IsPrescriptionOnly { get; }
    int MinStockLevel { get; }

    /// <summary>Must be an existing manufacturer (handler).</summary>
    int ManufacturerId { get; }

    /// <summary>Must be an existing dosage form (handler).</summary>
    int DosageFormId { get; }
}
