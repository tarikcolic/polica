namespace Market.Application.Modules.ExpiryAlerts.Queries.List;

/// <summary>
/// Polica (#16): an unknown level number or a too long search text is a bad request (400), not an empty list.
/// </summary>
/// <remarks>
/// ASP.NET Core binds ANY number to an enum (?level=7 becomes (ExpiryAlertLevel)7); IsInEnum accepts only the declared
/// values, as in the stock overview's validator (#14). The search limit is the medication name length, as in the catalog
/// search (#10).
/// </remarks>
public sealed class ListExpiryAlertsQueryValidator : AbstractValidator<ListExpiryAlertsQuery>
{
    public ListExpiryAlertsQueryValidator()
    {
        RuleFor(x => x.Level)
            .IsInEnum()
            .When(x => x.Level is not null)
            .WithMessage("Nepoznat nivo upozorenja.");

        RuleFor(x => x.Search)
            .MaximumLength(MedicationEntity.Constraints.NameMaxLength)
            .WithMessage($"Pretraga može imati najviše {MedicationEntity.Constraints.NameMaxLength} znakova.");
    }
}
