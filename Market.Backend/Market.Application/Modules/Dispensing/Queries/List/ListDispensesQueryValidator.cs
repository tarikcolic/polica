namespace Market.Application.Modules.Dispensing.Queries.List;

/// <summary>
/// Polica (#15): a date range whose end is before its start is a bad request (400), not an empty result (as for the
/// purchase order list, #12). An unknown type number is a 400 too.
/// </summary>
public sealed class ListDispensesQueryValidator : AbstractValidator<ListDispensesQuery>
{
    public ListDispensesQueryValidator()
    {
        // When(...): the rule only applies when both dates were sent.
        RuleFor(x => x.DispensedTo)
            .GreaterThanOrEqualTo(x => x.DispensedFrom)
            .When(x => x.DispensedFrom is not null && x.DispensedTo is not null)
            .WithMessage("Datum \"do\" ne može biti prije datuma \"od\".");

        RuleFor(x => x.Type)
            .IsInEnum()
            .When(x => x.Type is not null)
            .WithMessage("Nepoznata vrsta izdavanja.");
    }
}
