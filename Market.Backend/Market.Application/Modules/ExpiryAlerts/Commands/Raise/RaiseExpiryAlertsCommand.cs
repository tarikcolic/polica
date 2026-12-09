namespace Market.Application.Modules.ExpiryAlerts.Commands.Raise;

/// <summary>
/// Polica (#16): ONE run of the expiry alert job: check every stock item that still has packs and raise the alerts that
/// are missing. Returns a short summary.
/// </summary>
/// <remarks>
/// Sent from two places, so the job logic exists only once (in <see cref="RaiseExpiryAlertsCommandHandler"/>):
/// <list type="bullet">
/// <item>ExpiryAlertJob (Infrastructure, a BackgroundService): at startup and then every "ExpiryAlertJob:Interval";</item>
/// <item>POST api/expiry-alerts/run (administrator): on demand, for the demo and for testing.</item>
/// </list>
/// No input: everything comes from the database (stock, existing alerts, Settings thresholds) and the clock.
/// </remarks>
public sealed class RaiseExpiryAlertsCommand : IRequest<RaiseExpiryAlertsResultDto>
{
}

/// <summary>Polica (#16): what one run did; logged by the job and returned by the "run now" endpoint.</summary>
public sealed class RaiseExpiryAlertsResultDto
{
    /// <summary>Stock items with packs whose batch is within the first threshold (the only ones that can have a level).</summary>
    public required int CheckedStockItems { get; init; }

    /// <summary>New alerts raised in this run (0 when the job runs again with nothing new: idempotent).</summary>
    public required int CreatedAlerts { get; init; }

    /// <summary>
    /// true = another run was saving alerts at the same moment and this run's save hit the unique index; nothing of this
    /// run was saved, and the next run raises whatever may still be missing.
    /// </summary>
    public required bool ConcurrentRunDetected { get; init; }
}
