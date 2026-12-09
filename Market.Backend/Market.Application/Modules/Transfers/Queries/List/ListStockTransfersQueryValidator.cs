namespace Market.Application.Modules.Transfers.Queries.List;

/// <summary>
/// Polica (#18): an unknown direction or status number is a bad request (400), not an empty list.
/// </summary>
/// <remarks>
/// ASP.NET Core binds ANY number to an enum (?status=9 becomes (StockTransferStatus)9); IsInEnum accepts only the declared
/// values, as in the expiry alert list (#16).
/// </remarks>
public sealed class ListStockTransfersQueryValidator : AbstractValidator<ListStockTransfersQuery>
{
    public ListStockTransfersQueryValidator()
    {
        RuleFor(x => x.Direction)
            .IsInEnum()
            .When(x => x.Direction is not null)
            .WithMessage("Nepoznat smjer transfera.");

        RuleFor(x => x.Status)
            .IsInEnum()
            .When(x => x.Status is not null)
            .WithMessage("Nepoznat status transfera.");
    }
}
