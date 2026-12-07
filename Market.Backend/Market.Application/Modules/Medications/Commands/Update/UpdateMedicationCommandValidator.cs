using Market.Application.Modules.Medications.Common;

namespace Market.Application.Modules.Medications.Commands.Update;

/// <summary>
/// Polica (#10): format rules for <see cref="UpdateMedicationCommand"/>: a positive Id and the shared medication rules.
/// </summary>
public sealed class UpdateMedicationCommandValidator : AbstractValidator<UpdateMedicationCommand>
{
    public UpdateMedicationCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");

        Include(new MedicationFieldsValidator());
    }
}
