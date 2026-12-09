using Market.Application.Modules.ExpiryAlerts.Commands.Raise;
using Market.Shared.Options;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Market.Infrastructure.BackgroundJobs;

/// <summary>
/// Polica (#16): the expiry alert job: a background loop inside the API process that raises expiry alerts once at startup
/// and then every "ExpiryAlertJob:Interval" (default one hour).
/// </summary>
/// <remarks>
/// How it is built (issue #16, "Job"):
/// <list type="bullet">
/// <item><see cref="BackgroundService"/>: ASP.NET Core starts <see cref="ExecuteAsync"/> when the host starts (after
/// Program.cs has migrated the database) and cancels <c>stoppingToken</c> when the API shuts down. Registered with
/// AddHostedService in Infrastructure DependencyInjection.</item>
/// <item><see cref="PeriodicTimer"/>: <c>await timer.WaitForNextTickAsync(...)</c> waits for the next tick without
/// blocking a thread; runs never overlap inside one process, because the next wait starts only after a run finished.</item>
/// <item>A hosted service is a SINGLETON (one instance for the whole lifetime of the API), but the DbContext is SCOPED
/// (one per request). Injecting the DbContext here would keep one context forever (stale tracked data, not thread-safe).
/// So every run opens its own scope with <see cref="IServiceScopeFactory"/>, resolves MediatR from it, and disposes the
/// scope (and its DbContext) at the end of the run.</item>
/// <item>The work itself is the MediatR command RaiseExpiryAlertsCommand (Application layer), the same one the
/// administrator's "run now" endpoint sends: Clean Architecture keeps the business logic out of this hosting class.</item>
/// <item><c>stoppingToken</c> is passed down to every await (the command passes it to every EF call), so a shutdown
/// stops a running query instead of waiting for it.</item>
/// <item>Each run is wrapped in try/catch: an exception (e.g. the database is briefly unavailable) is logged and the loop
/// goes on to the next tick, instead of the whole job dying with it.</item>
/// </list>
/// </remarks>
public sealed class ExpiryAlertJob(
    IServiceScopeFactory scopeFactory,
    IOptions<ExpiryAlertJobOptions> options,
    ILogger<ExpiryAlertJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;

        if (!settings.Enabled)
        {
            logger.LogInformation("Expiry alert job is disabled (ExpiryAlertJob:Enabled = false).");
            return;
        }

        logger.LogInformation("Expiry alert job started; interval {Interval}.", settings.Interval);

        // One run right after startup (issue #16: "plus one run at startup"), then one per tick.
        await RunOnceAsync(stoppingToken);

        using var timer = new PeriodicTimer(settings.Interval);
        try
        {
            // false when the timer is disposed; an OperationCanceledException when the API is shutting down.
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await RunOnceAsync(stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown: nothing to log as an error.
        }
    }

    /// <summary>One run in its own DI scope; never throws (except on shutdown), so the loop survives a failed run.</summary>
    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            // A fresh scope = a fresh DbContext and IAppSettingsService for this run only; disposed at the end of "using".
            await using var scope = scopeFactory.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();

            var result = await sender.Send(new RaiseExpiryAlertsCommand(), stoppingToken);

            logger.LogInformation(
                "Expiry alert run: {Checked} stock items checked, {Created} alerts raised{Concurrent}.",
                result.CheckedStockItems,
                result.CreatedAlerts,
                result.ConcurrentRunDetected ? " (overlapped with another run)" : string.Empty);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw; // shutdown: let ExecuteAsync end
        }
        catch (Exception ex)
        {
            // Issue #16: "catch and log exceptions per run so one failure does not stop the loop".
            logger.LogError(ex, "Expiry alert run failed; the job tries again at the next interval.");
        }
    }
}
