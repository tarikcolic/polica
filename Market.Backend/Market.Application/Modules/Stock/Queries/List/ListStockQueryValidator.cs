namespace Market.Application.Modules.Stock.Queries.List;

/// <summary>
/// Polica (#14): rejects enum values that do not exist with a 400 instead of a 500.
/// </summary>
/// <remarks>
/// ASP.NET Core binds ANY number to an enum: ?alertLevel=7 becomes (ExpiryAlertLevel)7, which is not First, Second or
/// Expired. Without this rule ExpiryAlertRules.GetExpiryRange would throw for it (→ 500). IsInEnum accepts only the
/// declared values. The ValidationBehavior of MediatR runs this before the handler.
/// </remarks>
public sealed class ListStockQueryValidator : AbstractValidator<ListStockQuery>
{
    public ListStockQueryValidator()
    {
        RuleFor(x => x.AlertLevel)
            .IsInEnum()
            .When(x => x.AlertLevel is not null)
            .WithMessage("Nepoznat nivo upozorenja.");

        RuleFor(x => x.SortBy)
            .IsInEnum()
            .WithMessage("Nepoznata kolona za sortiranje.");
    }
}
