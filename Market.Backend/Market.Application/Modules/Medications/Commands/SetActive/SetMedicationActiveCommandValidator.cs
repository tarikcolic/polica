namespace Market.Application.Modules.Medications.Commands.SetActive;

/// <summary>
/// Polica (#10): rejects a non-positive Id with 400 before the database is queried.
/// </summary>
public sealed class SetMedicationActiveCommandValidator : AbstractValidator<SetMedicationActiveCommand>
{
    public SetMedicationActiveCommandValidator()
    {
        RuleFor(x => x.Id).GreaterThan(0).WithMessage("Id mora biti pozitivan broj.");
    }
}
