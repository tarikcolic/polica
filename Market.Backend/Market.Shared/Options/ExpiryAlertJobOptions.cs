namespace Market.Shared.Options;

/// <summary>
/// Polica (#16): "ExpiryAlertJob" section of appsettings.json, how often the expiry alert job runs.
/// <code>
/// "ExpiryAlertJob": { "Enabled": true, "Interval": "01:00:00" }
/// </code>
/// </summary>
/// <remarks>
/// An infrastructure setting (how the server works), so it lives in appsettings; the business thresholds the job uses
/// (90 / 30 days) are in the database, changed by the administrator in Settings (#11).
/// Hourly instead of "once a day at 02:00" (issue #16): the job is idempotent, so running more often costs nothing but a
/// few queries, and a plain interval needs no time-of-day arithmetic. A batch that crosses a threshold at midnight is
/// flagged within the hour.
/// Read by ExpiryAlertJob (Market.Infrastructure/BackgroundJobs); validated at startup in Infrastructure
/// DependencyInjection (Interval must be positive: PeriodicTimer rejects zero and negative periods).
/// </remarks>
public sealed class ExpiryAlertJobOptions
{
    public const string SectionName = "ExpiryAlertJob";

    /// <summary>
    /// false = the background job does not run by itself (the integration tests switch it off and trigger runs through
    /// the administrator endpoint, so the test database changes only when a test asks for it). Default true.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Time between two runs, e.g. "01:00:00" = one hour. The first run is right after startup.</summary>
    public TimeSpan Interval { get; init; } = TimeSpan.FromHours(1);
}
