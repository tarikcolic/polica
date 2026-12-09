using Market.Application.Modules.Medications.Queries.Search;

namespace Market.Application.Modules.Dispensing.Queries.DispensableMedications;

/// <summary>
/// Polica (#15): the same rules as the catalog search validator (#10): an empty search or an out-of-range limit is a bad
/// request (400). The Angular autocomplete never sends an empty text.
/// </summary>
public sealed class SearchDispensableMedicationsQueryValidator : AbstractValidator<SearchDispensableMedicationsQuery>
{
    public SearchDispensableMedicationsQueryValidator()
    {
        RuleFor(x => x.Q)
            .NotEmpty().WithMessage("Unesite dio naziva ili ATC šifre.")
            .MaximumLength(MedicationEntity.Constraints.NameMaxLength)
            .WithMessage($"Pretraga može imati najviše {MedicationEntity.Constraints.NameMaxLength} znakova.");

        RuleFor(x => x.Limit)
            .InclusiveBetween(1, SearchMedicationsQuery.MaxLimit)
            .WithMessage($"Limit mora biti između 1 i {SearchMedicationsQuery.MaxLimit}.");
    }
}
