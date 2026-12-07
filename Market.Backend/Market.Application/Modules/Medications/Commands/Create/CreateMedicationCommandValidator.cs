using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Commands.Create;

/// <summary>
/// Polica (#10): format rules for <see cref="CreateMedicationCommand"/>, all shared with the update command
/// (MedicationFieldsValidator).
/// </summary>
public sealed class CreateMedicationCommandValidator : AbstractValidator<CreateMedicationCommand>
{
    public CreateMedicationCommandValidator()
    {
        Include(new MedicationFieldsValidator());
    }
}
