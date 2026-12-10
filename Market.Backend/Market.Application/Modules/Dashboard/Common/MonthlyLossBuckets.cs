namespace Market.Application.Modules.Dashboard.Common;

/// <summary>Polica (#21): the write-off loss of one month (one bar of the chain dashboard's chart).</summary>
public sealed class MonthlyLossDto
{
    /// <summary>The month, as its first day ("2026-12-01"), a Sarajevo month.</summary>
    public required DateOnly Month { get; init; }

    /// <summary>Sum of Quantity × UnitCostSnapshot of the write-offs APPROVED in that month (KM); 0 when there were none.</summary>
    public required decimal Loss { get; init; }
}

/// <summary>
/// Polica (#21): the loss of one UTC hour, as the database adds it up (the input of <see cref="MonthlyLossBuckets"/>).
/// </summary>
/// <param name="HourStartUtc">The start of the hour, UTC (e.g. 2026-11-30 23:00Z).</param>
/// <param name="Loss">Sum of the losses approved in that hour.</param>
public sealed record HourlyLoss(DateTime HourStartUtc, decimal Loss);

/// <summary>
/// Polica (#21): turns the losses per UTC hour into the losses per Sarajevo month of the last N months, with the months
/// without write-offs as 0 (issue #21: "months with no write-offs still returned as 0, fill the gaps in C#").
/// A pure function (no database, no clock), so the unit tests check it on its own (MonthlyLossBucketsUnitTests).
/// </summary>
/// <remarks>
/// Why the database adds up per HOUR and not per month: ApprovedAt is UTC, but a write-off belongs to the month of its
/// approval in SARAJEVO time (the same rule as the loss report, #20). A write-off approved on 30.11. at 23:30 UTC was
/// approved on 1.12. at 00:30 in Sarajevo, so grouping by the UTC month would put it in November. SQL Server could
/// convert with AT TIME ZONE, but the InMemory test database cannot run that.
/// So the SQL groups by (year, month, day, hour) of the UTC timestamp, which every database can do, and this function
/// puts each hour into its Sarajevo month. That is exact: Sarajevo is UTC+1 or UTC+2 (whole hours), so a Sarajevo month
/// always starts at a whole UTC hour and no hour is split between two months. The SQL returns one row per hour that HAD
/// approvals, so the list is short.
/// </remarks>
public static class MonthlyLossBuckets
{
    /// <summary>
    /// The last <paramref name="monthCount"/> months up to and including <paramref name="currentMonth"/>, oldest first,
    /// each with the sum of the hours that fall into it. Hours outside the range are ignored.
    /// </summary>
    /// <param name="hours">Losses per UTC hour (any order).</param>
    /// <param name="currentMonth">The current Sarajevo month (any day of it; the first day is used).</param>
    /// <param name="monthCount">How many months (12 for the chart).</param>
    /// <param name="zone">The application's time zone (Sarajevo; TimeProvider.LocalTimeZone).</param>
    public static List<MonthlyLossDto> ToMonths(
        IEnumerable<HourlyLoss> hours, DateOnly currentMonth, int monthCount, TimeZoneInfo zone)
    {
        var lastMonth = new DateOnly(currentMonth.Year, currentMonth.Month, 1);
        var firstMonth = lastMonth.AddMonths(-(monthCount - 1));

        // Every month of the range starts with 0 (the gaps are filled HERE), keyed by its first day.
        var totals = new Dictionary<DateOnly, decimal>();
        for (var month = firstMonth; month <= lastMonth; month = month.AddMonths(1))
            totals[month] = 0m;

        foreach (var hour in hours)
        {
            // UTC hour → Sarajevo wall clock → the first day of its month.
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(hour.HourStartUtc, DateTimeKind.Utc), zone);
            var month = new DateOnly(local.Year, local.Month, 1);

            // An hour outside the 12 months (the caller's filter should already exclude it) is ignored.
            if (totals.ContainsKey(month))
                totals[month] += hour.Loss;
        }

        return totals
            .OrderBy(x => x.Key)
            .Select(x => new MonthlyLossDto { Month = x.Key, Loss = x.Value })
            .ToList();
    }
}
