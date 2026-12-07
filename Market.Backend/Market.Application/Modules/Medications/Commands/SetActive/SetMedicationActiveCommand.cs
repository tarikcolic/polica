namespace Market.Application.Modules.Medications.Commands.SetActive;

/// <summary>
/// Polica (#10): activates or deactivates a medication. Sent by two endpoints without a body:
/// POST api/medications/{id}/activate (IsActive = true) and POST api/medications/{id}/deactivate (IsActive = false).
/// One command with a flag, like SetPharmacyActiveCommand (#7) and SetSupplierActiveCommand (#9).
/// </summary>
public sealed class SetMedicationActiveCommand : IRequest<Unit>
{
    public required int Id { get; init; }

    /// <summary>true = activate, false = deactivate.</summary>
    public required bool IsActive { get; init; }
}
