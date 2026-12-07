namespace Market.Application.Modules.Medications.Queries.Search;

/// <summary>
/// Polica (#10): an empty search or an out-of-range limit is a bad request (400). An empty "q" would mean "the first
/// N medications", which no autocomplete needs.
/// </summary>
public sealed class SearchMedicationsQueryValidator : AbstractValidator<SearchMedicationsQuery>
{
    public SearchMedicationsQueryValidator()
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
