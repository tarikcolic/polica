using Market.Application.Modules.Dispensing.Common;

namespace Market.Application.Modules.Dispensing.Commands.Create;

/// <summary>
/// Polica (#15): format rules of a dispense: the type, the prescription number, and (shared with the preview) the lines.
/// A failure → 400 with field errors ("prescriptionNumber", "lines[0].quantity"), shown under the form's fields.
/// </summary>
/// <remarks>
/// "A prescription-only medication needs type Prescription" is NOT here: whether a medication is prescription-only is in
/// the database, so CreateDispenseCommandHandler checks it. The Angular form checks both rules before sending (issue
/// #15: "prescription rules enforced on both sides"); these server rules are the ones that count, because anyone can
/// call the API directly.
/// </remarks>
public sealed class CreateDispenseCommandValidator : AbstractValidator<CreateDispenseCommand>
{
    public CreateDispenseCommandValidator()
    {
        // IsInEnum: JSON can carry any number (e.g. 7); only 1 and 2 are dispense types.
        RuleFor(x => x.Type)
            .IsInEnum().WithMessage("Odaberite vrstu izdavanja (na recept ili bez recepta).");

        // Issue #15: "Type Prescription → PrescriptionNumber required". A CONDITIONAL rule: When(...) applies it only to
        // a prescription. Over the counter the number is not required (and DispenseEntity.Create does not store it).
        RuleFor(x => x.PrescriptionNumber)
            .NotEmpty().WithMessage("Broj recepta je obavezan za izdavanje na recept.")
            .When(x => x.Type == DispenseType.Prescription);

        // The length applies whenever something was sent (it is ignored over the counter, but must still fit).
        RuleFor(x => x.PrescriptionNumber)
            .MaximumLength(DispenseEntity.Constraints.PrescriptionNumberMaxLength)
            .WithMessage($"Broj recepta može imati najviše {DispenseEntity.Constraints.PrescriptionNumberMaxLength} znakova.");

        // Lines: 1..50, medication chosen, quantity 1..1000, no medication twice (shared with the preview).
        Include(new DispenseLinesValidator());
    }
}
