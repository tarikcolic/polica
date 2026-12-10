namespace Market.Application.Modules.WriteOffs.Queries.Losses;

/// <summary>
/// Polica (#20): the month range must not run backwards (400 on "toMonth"). Only year and month are compared.
/// </summary>
public sealed class GetLossReportQueryValidator : AbstractValidator<GetLossReportQuery>
{
    public GetLossReportQueryValidator()
    {
        RuleFor(x => x.ToMonth)
            .Must((query, to) => to!.Value.Year * 12 + to.Value.Month >= query.FromMonth!.Value.Year * 12 + query.FromMonth.Value.Month)
            .When(x => x.FromMonth is not null && x.ToMonth is not null)
            .WithMessage("Krajnji mjesec ne može biti prije početnog.");
    }
}
