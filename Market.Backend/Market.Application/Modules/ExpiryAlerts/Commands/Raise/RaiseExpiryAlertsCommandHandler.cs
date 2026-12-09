using Market.Application.Modules.Settings.Common;
using Microsoft.Extensions.Logging;

namespace Market.Application.Modules.ExpiryAlerts.Commands.Raise;

/// <summary>
/// Polica (#16): the work of one expiry alert run (issue #16, "Job"): "for every StockItem with Quantity &gt; 0: compute the
/// level; if no alert exists for (StockItemId, level), insert one. Only the current level, no backfill."
/// </summary>
/// <remarks>
/// Three steps, two read queries and one save, whatever the number of stock items:
/// <list type="number">
/// <item>the thresholds from Settings (#11), read on EVERY run, so a change by the administrator counts from the next
/// run on (acceptance criterion);</item>
/// <item>the candidates: stock items with packs whose batch expires within the first threshold (a batch further away
/// cannot have a level, so it is not even loaded), and the levels their alerts already have;</item>
/// <item>per candidate, the pure Domain rule ExpiryAlertRules.LevelToRaise decides; the new alerts are saved with ONE
/// SaveChangesAsync.</item>
/// </list>
/// Idempotent: a second run finds every level already in the existing alerts and adds nothing. The job never deletes or
/// changes an alert, so raising the thresholds later keeps the old alerts.
///
/// Two runs at the same moment (the hourly timer and the administrator's "run now", or two API instances) could both
/// decide to insert the same (StockItemId, Level). The unique index lets the first one in; the second SaveChangesAsync
/// throws DbUpdateException and its whole transaction is rolled back. That case is caught below and reported, not
/// treated as an error, because the other run has done (or is doing) the same work.
/// </remarks>
public sealed class RaiseExpiryAlertsCommandHandler(
    IAppDbContext ctx,
    IAppSettingsService appSettings,
    TimeProvider timeProvider,
    ILogger<RaiseExpiryAlertsCommandHandler> logger)
    : IRequestHandler<RaiseExpiryAlertsCommand, RaiseExpiryAlertsResultDto>
{
    public async Task<RaiseExpiryAlertsResultDto> Handle(RaiseExpiryAlertsCommand request, CancellationToken ct)
    {
        // 1) Thresholds of THIS run (Settings, #11) and today's date in Sarajevo.
        var settings = await appSettings.GetAsync(ct);
        var first = settings.ExpiryAlertFirstThresholdDays;
        var second = settings.ExpiryAlertSecondThresholdDays;
        var today = timeProvider.GetToday();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        // Only a batch with at most "first" days left can have a level (ExpiryAlertRules.GetLevel), so the SQL filter
        // ExpiryDate <= today + first leaves out everything else (most of the stock) before it is loaded.
        var latestRelevantExpiry = today.AddDays(first);

        // 2a) The candidates: Id and expiry only (a projection, nothing tracked). Quantity > 0: issue #16 ("for every
        //     StockItem with Quantity > 0"); an empty shelf needs no alert.
        var candidates = await ctx.StockItems
            .AsNoTracking()
            .Where(x => x.Quantity > 0 && x.Batch.ExpiryDate <= latestRelevantExpiry)
            .Select(x => new { x.Id, x.Batch.ExpiryDate })
            .ToListAsync(ct);

        // 2b) The levels the candidates already have, with the SAME filter written on the alert's stock item (a JOIN), so
        //     there is no long "StockItemId IN (...)" list. ToLookup: stock item Id → its levels (0 to 3 of them).
        var existing = (await ctx.ExpiryAlerts
                .AsNoTracking()
                .Where(x => x.StockItem.Quantity > 0 && x.StockItem.Batch.ExpiryDate <= latestRelevantExpiry)
                .Select(x => new { x.StockItemId, x.Level })
                .ToListAsync(ct))
            .ToLookup(x => x.StockItemId, x => x.Level);

        // 3) The Domain decides per stock item; only the missing alerts are added.
        var raised = new List<ExpiryAlertEntity>();

        foreach (var candidate in candidates)
        {
            var level = ExpiryAlertRules.LevelToRaise(
                candidate.ExpiryDate, today, first, second, existing[candidate.Id].ToList());

            if (level is { } newLevel)
                raised.Add(ExpiryAlertEntity.Raise(candidate.Id, newLevel, nowUtc));
        }

        if (raised.Count == 0)
            return Result(candidates.Count, created: 0, concurrent: false);

        ctx.ExpiryAlerts.AddRange(raised);

        try
        {
            await ctx.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
        {
            // Was it the overlap described above? Then at least one of the alerts we tried to insert now exists (the
            // unique index only fails when the same (StockItemId, Level) is already there). Any other database error
            // (none expected: the stock items exist and are never deleted) is not hidden: it is rethrown.
            var stockItemIds = raised.Select(x => x.StockItemId).ToList();
            var insertedByOtherRun = await ctx.ExpiryAlerts
                .AsNoTracking()
                .Where(x => stockItemIds.Contains(x.StockItemId))
                .Select(x => new { x.StockItemId, x.Level })
                .ToListAsync(ct);

            var overlap = raised.Any(r => insertedByOtherRun.Any(e => e.StockItemId == r.StockItemId && e.Level == r.Level));
            if (!overlap)
                throw;

            logger.LogWarning(ex,
                "Expiry alert run overlapped with another run; nothing saved by this run, the next run completes any rest.");
            return Result(candidates.Count, created: 0, concurrent: true);
        }

        return Result(candidates.Count, raised.Count, concurrent: false);
    }

    private static RaiseExpiryAlertsResultDto Result(int checkedCount, int created, bool concurrent) => new()
    {
        CheckedStockItems = checkedCount,
        CreatedAlerts = created,
        ConcurrentRunDetected = concurrent
    };
}
