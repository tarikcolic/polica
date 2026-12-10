using Market.Application.Modules.Dashboard.Common;
using Market.Application.Modules.Settings.Common;

namespace Market.Application.Modules.Dashboard.Queries.Chain;

/// <summary>
/// Polica (#21): builds the chain dashboard: the cards (DashboardCards), the loss per month of the last 12 months, and
/// per pharmacy the stock value and this month's loss.
/// </summary>
/// <remarks>
/// Administrator only (the endpoint's "Admin" policy, checked again here). Every sum is computed by the database
/// (issue #21: "aggregates computed in SQL"); C# only fills the months without write-offs and joins the three small
/// per-pharmacy results by Id. SQL statements: 3 for the cards, 1 for the chart (per UTC hour, see
/// MonthlyLossBuckets), 3 for the table (pharmacies, stock value per pharmacy, this month's loss per pharmacy).
/// "This month" and the 12 months are Sarajevo months by the write-off's ApprovedAt, as in the loss report (#20), so
/// the dashboard and the report show the same numbers for the same month.
/// </remarks>
public sealed class GetChainDashboardQueryHandler(
    IAppDbContext ctx,
    IAppCurrentUser currentUser,
    IAppSettingsService appSettings,
    TimeProvider timeProvider)
    : IRequestHandler<GetChainDashboardQuery, GetChainDashboardQueryDto>
{
    /// <summary>The chart covers the last 12 months including the current one (issue #21).</summary>
    private const int ChartMonths = 12;

    public async Task<GetChainDashboardQueryDto> Handle(GetChainDashboardQuery request, CancellationToken ct)
    {
        if (!currentUser.IsAdmin)
            throw new MarketForbiddenException("Pregled lanca vidi samo administrator.");

        var today = timeProvider.GetToday();
        var currentMonth = new DateOnly(today.Year, today.Month, 1);

        // --- Cards of the whole chain (pharmacyId null) ---
        var cards = await ctx.GetCardsAsync(appSettings, pharmacyId: null, today, ct);

        // --- Chart: approved write-offs of the last 12 Sarajevo months, summed per UTC hour by SQL ---
        var chartFromUtc = timeProvider.ToUtcStartOfDay(currentMonth.AddMonths(-(ChartMonths - 1)));
        var monthStartUtc = timeProvider.ToUtcStartOfDay(currentMonth);
        var nextMonthUtc = timeProvider.ToUtcStartOfDay(currentMonth.AddMonths(1));

        var approved = ctx.WriteOffs.AsNoTracking()
            .Where(x => x.Status == WriteOffStatus.Approved && x.ApprovedAt >= chartFromUtc && x.ApprovedAt < nextMonthUtc);

        // GROUP BY year, month, day, hour of the UTC timestamp: one row per hour that had approvals.
        var perHour = await approved
            .Select(x => new { At = x.ApprovedAt!.Value, Loss = x.Quantity * (x.UnitCostSnapshot ?? 0m) })
            .GroupBy(x => new { x.At.Year, x.At.Month, x.At.Day, x.At.Hour })
            .Select(g => new { g.Key.Year, g.Key.Month, g.Key.Day, g.Key.Hour, Loss = g.Sum(x => x.Loss) })
            .ToListAsync(ct);

        // C#: each UTC hour into its Sarajevo month, and the months without write-offs as 0 (issue #21).
        var lossByMonth = MonthlyLossBuckets.ToMonths(
            perHour.Select(h => new HourlyLoss(new DateTime(h.Year, h.Month, h.Day, h.Hour, 0, 0, DateTimeKind.Utc), h.Loss)),
            currentMonth,
            ChartMonths,
            timeProvider.LocalTimeZone);

        // --- Table: per pharmacy ---
        var pharmacies = await ctx.Pharmacies.AsNoTracking()
            .OrderBy(x => x.Code)
            .Select(x => new { x.Id, Name = x.Code + " " + x.Name, x.IsActive })
            .ToListAsync(ct);

        // SUM(Quantity * AverageUnitCost) GROUP BY PharmacyId.
        var stockValues = await ctx.StockItems.AsNoTracking()
            .GroupBy(x => x.PharmacyId)
            .Select(g => new { PharmacyId = g.Key, Value = g.Sum(x => x.Quantity * x.AverageUnitCost) })
            .ToDictionaryAsync(x => x.PharmacyId, x => x.Value, ct);

        // This month's loss GROUP BY the pharmacy of the write-off's stock item (projected first, so the navigation
        // becomes a JOIN before the GROUP BY).
        var monthLosses = await approved
            .Where(x => x.ApprovedAt >= monthStartUtc)
            .Select(x => new { x.StockItem.PharmacyId, Loss = x.Quantity * (x.UnitCostSnapshot ?? 0m) })
            .GroupBy(x => x.PharmacyId)
            .Select(g => new { PharmacyId = g.Key, Loss = g.Sum(x => x.Loss) })
            .ToDictionaryAsync(x => x.PharmacyId, x => x.Loss, ct);

        var rows = pharmacies
            // A deactivated pharmacy without stock and without losses has nothing to show.
            .Where(p => p.IsActive || stockValues.GetValueOrDefault(p.Id) != 0m || monthLosses.ContainsKey(p.Id))
            .Select(p => new ChainDashboardPharmacyRowDto
            {
                PharmacyId = p.Id,
                PharmacyName = p.Name,
                IsActive = p.IsActive,
                StockValue = stockValues.GetValueOrDefault(p.Id),
                LossThisMonth = monthLosses.GetValueOrDefault(p.Id)
            })
            .ToList();

        return new GetChainDashboardQueryDto
        {
            Cards = cards,
            LossByMonth = lossByMonth,
            LossThisMonth = lossByMonth[^1].Loss,
            Pharmacies = rows
        };
    }
}
