using Market.Application.Modules.Settings.Common;

namespace Market.Application.Modules.Dashboard.Common;

/// <summary>
/// Polica (#21): computes <see cref="DashboardCardsDto"/> for the whole chain (pharmacyId null) or one pharmacy, so the
/// two dashboards compute their cards with the same code (and the same numbers for one pharmacy).
/// </summary>
/// <remarks>
/// Three SQL statements, every aggregate computed by the database (issue #21: "aggregates computed in SQL"):
/// <list type="number">
/// <item>the stock figures in ONE statement: the rows are reduced to (quantity, cost, expiry date), grouped by a
/// constant (= one group of all rows), and the SUMs / COUNTs with a condition (SUM(CASE WHEN … THEN … ELSE 0 END))
/// run over that group;</item>
/// <item>COUNT of the open purchase orders;</item>
/// <item>COUNT of the transfers in progress.</item>
/// </list>
/// </remarks>
public static class DashboardCards
{
    public static async Task<DashboardCardsDto> GetCardsAsync(
        this IAppDbContext ctx,
        IAppSettingsService appSettings,
        int? pharmacyId,
        DateOnly today,
        CancellationToken ct)
    {
        // The level ranges, exactly as the stock overview filters them (Settings thresholds, #11).
        var settings = await appSettings.GetAsync(ct);
        var first = ExpiryAlertRules.GetExpiryRange(ExpiryAlertLevel.First, today,
            settings.ExpiryAlertFirstThresholdDays, settings.ExpiryAlertSecondThresholdDays);
        var second = ExpiryAlertRules.GetExpiryRange(ExpiryAlertLevel.Second, today,
            settings.ExpiryAlertFirstThresholdDays, settings.ExpiryAlertSecondThresholdDays);

        // The First range always has a lower limit (the Second level's end); the Second range's lower limit is today.
        var firstAfter = first.ExpiresAfter!.Value;
        var firstUntil = first.ExpiresOnOrBefore;
        var secondAfter = second.ExpiresAfter!.Value;
        var secondUntil = second.ExpiresOnOrBefore;

        var stock = ctx.StockItems.AsNoTracking();
        if (pharmacyId is { } id)
            stock = stock.Where(s => s.PharmacyId == id);

        // 1) The stock figures in one statement. The Select first reduces each row to the three columns needed (and
        //    turns the navigation s.Batch.ExpiryDate into a JOIN), then GroupBy(_ => 1) makes one group of all rows.
        //    No rows (a new pharmacy) → no group → null → zeros below.
        var figures = await stock
            .Select(s => new { s.Quantity, Value = s.Quantity * s.AverageUnitCost, s.Batch.ExpiryDate })
            .GroupBy(_ => 1)
            .Select(g => new
            {
                StockValue = g.Sum(x => x.Value),
                FirstCount = g.Count(x => x.Quantity > 0 && x.ExpiryDate > firstAfter && x.ExpiryDate <= firstUntil),
                SecondCount = g.Count(x => x.Quantity > 0 && x.ExpiryDate > secondAfter && x.ExpiryDate <= secondUntil),
                // "Expired" = expiry day today or earlier, the red "Istekla" badge (#14).
                ExpiredValue = g.Sum(x => x.ExpiryDate <= today ? x.Value : 0m),
                ExpiredCount = g.Count(x => x.Quantity > 0 && x.ExpiryDate <= today)
            })
            .FirstOrDefaultAsync(ct);

        // 2) Open purchase orders: sent and still waiting for (part of) the goods (#12, #13).
        var orders = ctx.PurchaseOrders.AsNoTracking()
            .Where(x => x.Status == PurchaseOrderStatus.Sent || x.Status == PurchaseOrderStatus.PartiallyReceived);
        if (pharmacyId is { } orderPharmacy)
            orders = orders.Where(x => x.PharmacyId == orderPharmacy);

        // 3) Transfers in progress: started and not ended (#18, #19). For a pharmacy: it is the source OR the destination.
        var transfers = ctx.StockTransfers.AsNoTracking()
            .Where(x => x.Status == StockTransferStatus.Requested
                        || x.Status == StockTransferStatus.Approved
                        || x.Status == StockTransferStatus.Shipped);
        if (pharmacyId is { } transferPharmacy)
            transfers = transfers.Where(x => x.FromStockItem.PharmacyId == transferPharmacy || x.ToPharmacyId == transferPharmacy);

        return new DashboardCardsDto
        {
            StockValue = figures?.StockValue ?? 0m,
            FirstLevelBatchCount = figures?.FirstCount ?? 0,
            SecondLevelBatchCount = figures?.SecondCount ?? 0,
            ExpiredStockValue = figures?.ExpiredValue ?? 0m,
            ExpiredBatchCount = figures?.ExpiredCount ?? 0,
            OpenPurchaseOrderCount = await orders.CountAsync(ct),
            TransfersInProgressCount = await transfers.CountAsync(ct)
        };
    }
}
