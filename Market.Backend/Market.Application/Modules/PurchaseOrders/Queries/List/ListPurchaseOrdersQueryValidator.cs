namespace Market.Application.Modules.PurchaseOrders.Queries.List;

/// <summary>
/// Polica (#12): a date range whose end is before its start is a bad request (400), not an empty result.
/// </summary>
public sealed class ListPurchaseOrdersQueryValidator : AbstractValidator<ListPurchaseOrdersQuery>
{
    public ListPurchaseOrdersQueryValidator()
    {
        // When(...): the rule only applies when both dates were sent.
        RuleFor(x => x.CreatedTo)
            .GreaterThanOrEqualTo(x => x.CreatedFrom)
            .When(x => x.CreatedFrom is not null && x.CreatedTo is not null)
            .WithMessage("Datum \"do\" ne može biti prije datuma \"od\".");
    }
}
