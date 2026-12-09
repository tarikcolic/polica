namespace Market.Application.Modules.ExpiryAlerts.Queries.List;

/// <summary>
/// Polica (#16): GET api/expiry-alerts?level=2&amp;acknowledged=false&amp;search=parac&amp;paging.page=1. One page of expiry
/// alerts, the batch that expires first on top.
/// </summary>
/// <remarks>
/// BasePagedQuery adds <c>Paging</c>. Every filter is optional (null = not applied), except <see cref="IncludeResolved"/>
/// (default false: alerts whose stock is already gone are hidden, like the empty stock items of #14).
/// Scoping (issue #16): a manager or pharmacist always sees only their own pharmacy; the administrator sees the whole
/// chain and may narrow it with <see cref="PharmacyId"/>.
/// With acknowledged=false and the default IncludeResolved=false the list shows exactly what the header badge counts.
/// </remarks>
public sealed class ListExpiryAlertsQuery : BasePagedQuery<ListExpiryAlertsQueryDto>
{
    /// <summary>Optional: only this level (1 First, 2 Second, 3 Expired).</summary>
    public ExpiryAlertLevel? Level { get; init; }

    /// <summary>Optional: true = only acknowledged, false = only not yet acknowledged, null = both.</summary>
    public bool? Acknowledged { get; init; }

    /// <summary>Optional: medication name contains it, ATC code starts with it, or lot number starts with it (as in #14).</summary>
    public string? Search { get; init; }

    /// <summary>false (default) = only open alerts (Resolution None); true = also the resolved ones (sold out, ...).</summary>
    public bool IncludeResolved { get; init; }

    /// <summary>Optional, administrator only: only this pharmacy. Ignored for a manager or pharmacist.</summary>
    public int? PharmacyId { get; init; }
}
