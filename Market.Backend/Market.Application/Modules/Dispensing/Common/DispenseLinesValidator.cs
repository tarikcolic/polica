namespace Market.Application.Modules.Dispensing.Common;

/// <summary>
/// Polica (#15): format rules of the requested lines, shared by the create command and the preview through
/// Include(new DispenseLinesValidator()). ValidationBehavior runs it before the handler; a failure → 400 with one field
/// error per problem, e.g. "lines[1].quantity", which the Angular form puts under that line.
/// </summary>
/// <remarks>
/// Like every validator in the project it does not read the database: "the medication exists and is active" and "there
/// is enough stock" are checked in the handlers (<see cref="DispenseAllocation"/>).
/// </remarks>
public sealed class DispenseLinesValidator : AbstractValidator<IDispenseLines>
{
    public DispenseLinesValidator()
    {
        // At least one line. NotEmpty also catches "lines": null.
        RuleFor(x => x.Lines)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Izdavanje mora imati bar jednu stavku.")
            .Must(lines => lines.Count <= DispenseEntity.Constraints.MaxLines)
            .WithMessage($"Izdavanje može imati najviše {DispenseEntity.Constraints.MaxLines} stavki.");

        // One set of rules per line; errors are named "Lines[0].MedicationId", "Lines[1].Quantity", ...
        RuleForEach(x => x.Lines).ChildRules(line =>
        {
            line.RuleFor(x => x.MedicationId)
                .GreaterThan(0).WithMessage("Lijek je obavezan.");

            line.RuleFor(x => x.Quantity)
                .GreaterThan(0).WithMessage("Količina mora biti veća od 0.")
                .LessThanOrEqualTo(DispenseEntity.Constraints.QuantityMax)
                .WithMessage($"Količina može biti najviše {DispenseEntity.Constraints.QuantityMax}.");
        });

        // No medication twice. This rule is about CORRECTNESS, not only tidiness: the allocator runs once per line on
        // the same stock, so two lines of the same medication would each "see" all of its packs and could together
        // allocate more than there is. One line per medication means one allocation per medication.
        // Reported on the REPEATED line ("Lines[2].MedicationId"), not on the first one.
        RuleFor(x => x.Lines).Custom((lines, context) =>
        {
            if (lines is null)
                return; // NotEmpty above already reported it

            var seen = new HashSet<int>();
            for (var i = 0; i < lines.Count; i++)
            {
                // HashSet.Add returns false when the Id is already in the set. Id 0 = "no medication" (reported above).
                if (lines[i].MedicationId > 0 && !seen.Add(lines[i].MedicationId))
                    context.AddFailure($"Lines[{i}].MedicationId", "Ovaj lijek je već naveden u drugoj stavci; spojite količine.");
            }
        });
    }
}
