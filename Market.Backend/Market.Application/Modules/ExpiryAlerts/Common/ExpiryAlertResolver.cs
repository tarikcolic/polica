namespace Market.Application.Modules.ExpiryAlerts.Common;

/// <summary>
/// Polica (#19): closes the open expiry alerts of stock items that an operation has just EMPTIED, written once for every
/// route that takes packs off a shelf: dispense (#15, Resolution SoldOut), transfer shipment (#19, Transferred) and,
/// later, write-off (#20, WrittenOff).
/// </summary>
/// <remarks>
/// Issue #16: "Resolution is set by #19, #20 and #15 when the stock item reaches zero by that route". The code was first
/// written inside the dispense handler (#16); #19 moved it here, so the rule is in one place.
/// It only CHANGES tracked alerts in memory: the caller saves them in its own SaveChangesAsync, together with the stock
/// change that emptied the shelf, so "stock item at 0" and "alert resolved" are written in one transaction or not at all.
/// </remarks>
public static class ExpiryAlertResolver
{
    /// <summary>
    /// For the given stock items that are now at 0 packs: sets <paramref name="resolution"/> on their OPEN alerts
    /// (Resolution None). Stock items that still have packs are skipped (their alerts stay open). One SQL query for all
    /// of them; none when no stock item was emptied.
    /// </summary>
    /// <param name="ctx">The handler's DbContext (the alerts are loaded TRACKED, so its SaveChangesAsync writes them).</param>
    /// <param name="stockItems">The stock items the operation changed, AFTER the change (their Quantity is the new one).</param>
    /// <param name="resolution">The route that emptied them: SoldOut, Transferred or WrittenOff.</param>
    /// <param name="ct">Cancellation token of the request.</param>
    public static async Task ResolveAlertsOfEmptiedStockAsync(
        this IAppDbContext ctx,
        IEnumerable<StockItemEntity> stockItems,
        ExpiryAlertResolution resolution,
        CancellationToken ct)
    {
        var emptiedStockItemIds = stockItems
            .Where(x => x.Quantity == 0)
            .Select(x => x.Id)
            .ToList();

        if (emptiedStockItemIds.Count == 0)
            return;

        // WHERE StockItemId IN (...) AND Resolution = 0; tracked, because Resolve() changes them.
        var openAlerts = await ctx.ExpiryAlerts
            .Where(x => emptiedStockItemIds.Contains(x.StockItemId))
            .Open()
            .ToListAsync(ct);

        // ExpiryAlertEntity.Resolve sets it once; an alert that is already resolved is not in this list.
        foreach (var alert in openAlerts)
            alert.Resolve(resolution);
    }
}
