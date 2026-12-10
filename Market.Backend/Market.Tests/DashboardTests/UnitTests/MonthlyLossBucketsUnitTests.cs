using Market.Application.Modules.Dashboard.Common;

namespace Market.Tests.DashboardTests.UnitTests;

/// <summary>
/// Polica (#21): the chart's months (MonthlyLossBuckets), tested without a database: 12 months including the empty ones
/// (acceptance criterion "chart shows 12 months including zero months"), and every UTC hour in its SARAJEVO month,
/// also around midnight and around the summer time change.
/// </summary>
public class MonthlyLossBucketsUnitTests
{
    private static readonly TimeZoneInfo Sarajevo = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sarajevo");
    private static readonly DateOnly December2026 = new(2026, 12, 1);

    private static DateTime Utc(int year, int month, int day, int hour) => new(year, month, day, hour, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NoWriteOffs_Gives12Months_AllZero_OldestFirst_CurrentMonthLast()
    {
        var months = MonthlyLossBuckets.ToMonths([], December2026, 12, Sarajevo);

        Assert.Equal(12, months.Count);
        Assert.Equal(new DateOnly(2026, 1, 1), months[0].Month);
        Assert.Equal(December2026, months[^1].Month);
        Assert.All(months, x => Assert.Equal(0m, x.Loss));

        // consecutive months, no gaps and no duplicates
        for (var i = 1; i < months.Count; i++)
            Assert.Equal(months[i - 1].Month.AddMonths(1), months[i].Month);
    }

    [Fact]
    public void LossesOfOneMonth_AreAdded_OtherMonthsStayZero()
    {
        var months = MonthlyLossBuckets.ToMonths(
            [new HourlyLoss(Utc(2026, 7, 10, 9), 12.50m), new HourlyLoss(Utc(2026, 7, 20, 14), 7.50m)],
            December2026, 12, Sarajevo);

        Assert.Equal(20.00m, months.Single(x => x.Month == new DateOnly(2026, 7, 1)).Loss);
        Assert.Equal(20.00m, months.Sum(x => x.Loss)); // nothing anywhere else
    }

    [Fact]
    public void WinterMidnight_23hUtcOnTheLastDay_BelongsToTheNextSarajevoMonth()
    {
        // Winter: Sarajevo = UTC+1. 30.11. 23:00 UTC = 1.12. 00:00 in Sarajevo → December, not November.
        // 30.11. 22:00 UTC = 30.11. 23:00 in Sarajevo → still November.
        var months = MonthlyLossBuckets.ToMonths(
            [new HourlyLoss(Utc(2026, 11, 30, 23), 5m), new HourlyLoss(Utc(2026, 11, 30, 22), 3m)],
            December2026, 12, Sarajevo);

        Assert.Equal(5m, months.Single(x => x.Month == December2026).Loss);
        Assert.Equal(3m, months.Single(x => x.Month == new DateOnly(2026, 11, 1)).Loss);
    }

    [Fact]
    public void SummerMidnight_22hUtcOnTheLastDay_BelongsToTheNextSarajevoMonth()
    {
        // Summer: Sarajevo = UTC+2. 31.5. 22:00 UTC = 1.6. 00:00 → June; 31.5. 21:00 UTC = 31.5. 23:00 → May.
        var months = MonthlyLossBuckets.ToMonths(
            [new HourlyLoss(Utc(2026, 5, 31, 22), 4m), new HourlyLoss(Utc(2026, 5, 31, 21), 6m)],
            December2026, 12, Sarajevo);

        Assert.Equal(4m, months.Single(x => x.Month == new DateOnly(2026, 6, 1)).Loss);
        Assert.Equal(6m, months.Single(x => x.Month == new DateOnly(2026, 5, 1)).Loss);
    }

    [Fact]
    public void HoursOutsideTheTwelveMonths_AreIgnored()
    {
        // December 2025 is the 13th month back; January 2027 is after the current month.
        var months = MonthlyLossBuckets.ToMonths(
            [new HourlyLoss(Utc(2025, 12, 15, 10), 99m), new HourlyLoss(Utc(2027, 1, 5, 10), 99m)],
            December2026, 12, Sarajevo);

        Assert.All(months, x => Assert.Equal(0m, x.Loss));
    }
}
