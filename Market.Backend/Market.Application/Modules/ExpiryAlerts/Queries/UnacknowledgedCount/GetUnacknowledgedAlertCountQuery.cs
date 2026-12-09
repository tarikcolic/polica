namespace Market.Application.Modules.ExpiryAlerts.Queries.UnacknowledgedCount;

/// <summary>
/// Polica (#16): GET api/expiry-alerts/unacknowledged-count. The number on the bell in the header: alerts of the user's
/// pharmacy (administrator: the whole chain) that nobody has acknowledged and whose batch is still on the shelf.
/// </summary>
public sealed class GetUnacknowledgedAlertCountQuery : IRequest<UnacknowledgedAlertCountDto>
{
}

/// <summary>Polica (#16): { "count": 3 }. An object rather than a bare number, so a field can be added later.</summary>
public sealed class UnacknowledgedAlertCountDto
{
    public required int Count { get; init; }
}
