namespace Market.Application.Modules.ExpiryAlerts.Commands.Acknowledge;

/// <summary>
/// Polica (#16): POST api/expiry-alerts/{id}/acknowledge (no body). A pharmacist or manager confirms they have seen the
/// alert; it then leaves the header badge.
/// </summary>
public sealed class AcknowledgeExpiryAlertCommand : IRequest<Unit>
{
    /// <summary>From the route; the controller sets it.</summary>
    public required int Id { get; init; }
}
