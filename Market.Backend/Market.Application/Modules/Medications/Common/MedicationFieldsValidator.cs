using System.Text.RegularExpressions;

namespace Market.Application.Modules.Medications.Common;

/// <summary>
/// Polica (#10): format rules shared by the create and update commands (see <see cref="IMedicationFields"/>).
/// Run by ValidationBehavior before the handlers; a failure → 400 with one field error per property.
/// </summary>
/// <remarks>
/// Never reads the database (project rule, see ValidationBehavior): "the manufacturer exists" and "this medication
/// is not a duplicate" are checked in the handlers (<see cref="MedicationRuleChecks"/>).
/// </remarks>
public sealed class MedicationFieldsValidator : AbstractValidator<IMedicationFields>
{
    /// <summary>The ATC pattern, compiled once (the validator is created for every request).</summary>
    private static readonly Regex AtcCodeRegex = new(MedicationEntity.Constraints.AtcCodePattern, RegexOptions.Compiled);

    public MedicationFieldsValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Naziv je obavezan.")
            .MaximumLength(MedicationEntity.Constraints.NameMaxLength)
            .WithMessage($"Naziv može imati najviše {MedicationEntity.Constraints.NameMaxLength} znakova.");

        // The value is trimmed and uppercased BEFORE the pattern is tested (MedicationRuleChecks.NormalizeAtcCode,
        // the same function the handlers use to store it), so "n02be01" passes and is saved as "N02BE01", but
        // "N2BE01" (one digit missing) or "N02BE1X" fails. Cascade.Stop: an empty code gets one message.
        RuleFor(x => x.AtcCode)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("ATC šifra je obavezna.")
            .Must(code => AtcCodeRegex.IsMatch(MedicationRuleChecks.NormalizeAtcCode(code)))
            .WithMessage("ATC šifra mora imati oblik slovo, 2 cifre, 2 slova, 2 cifre (npr. N02BE01).");

        RuleFor(x => x.Strength)
            .NotEmpty().WithMessage("Jačina je obavezna.")
            .MaximumLength(MedicationEntity.Constraints.StrengthMaxLength)
            .WithMessage($"Jačina može imati najviše {MedicationEntity.Constraints.StrengthMaxLength} znakova.");

        // Same rules as the CHECK constraints in MedicationEntityConfiguration (the database guard).
        RuleFor(x => x.PackSize)
            .GreaterThan(0).WithMessage("Pakovanje mora imati bar jednu jedinicu.");

        RuleFor(x => x.MinStockLevel)
            .GreaterThanOrEqualTo(0).WithMessage("Minimalna zaliha ne može biti negativna.");

        RuleFor(x => x.ManufacturerId)
            .GreaterThan(0).WithMessage("Proizvođač je obavezan.");

        RuleFor(x => x.DosageFormId)
            .GreaterThan(0).WithMessage("Farmaceutski oblik je obavezan.");
    }
}
