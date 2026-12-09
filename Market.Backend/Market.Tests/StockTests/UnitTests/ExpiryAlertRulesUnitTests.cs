using Market.Domain.Common;
using Market.Domain.Entities.Stock;

namespace Market.Tests.StockTests.UnitTests;

/// <summary>
/// Polica (#14): days left and the expiry alert level (ExpiryAlertRules, Domain), plus the shelf location of a stock
/// item. Pure functions with a FIXED "today", so the result never depends on the day the tests run.
/// </summary>
/// <remarks>
/// The level boundaries are the unit tests issue #16 asks for ("boundaries at exactly the first threshold, the second
/// threshold, 1 day, 0 days, past expiry"); #14 needs the same rules for the badge colour and the alert level filter,
/// so they are written here and #16 reuses them.
/// </remarks>
public class ExpiryAlertRulesUnitTests
{
    // A fixed day and the default thresholds from Settings (#11).
    private static readonly DateOnly Today = new(2026, 12, 10);
    private const int First = 90;
    private const int Second = 30;

    [Theory]
    // further than the first threshold: no warning
    [InlineData(91, null)]
    // exactly the first threshold: First (≤ 90)
    [InlineData(90, ExpiryAlertLevel.First)]
    // one day above the second threshold: still First
    [InlineData(31, ExpiryAlertLevel.First)]
    // exactly the second threshold: Second (≤ 30), not First, although 30 is also ≤ 90
    [InlineData(30, ExpiryAlertLevel.Second)]
    // expires tomorrow
    [InlineData(1, ExpiryAlertLevel.Second)]
    // expires today: 0 days left already counts as expired (issue #16: daysLeft <= 0)
    [InlineData(0, ExpiryAlertLevel.Expired)]
    // expired three days ago
    [InlineData(-3, ExpiryAlertLevel.Expired)]
    public void GetLevel_AtTheBoundaries(int daysLeft, ExpiryAlertLevel? expected)
    {
        var expiry = Today.AddDays(daysLeft);

        Assert.Equal(daysLeft, ExpiryAlertRules.DaysLeft(expiry, Today));
        Assert.Equal(expected, ExpiryAlertRules.GetLevel(expiry, Today, First, Second));
    }

    [Fact]
    public void GetLevel_FollowsChangedThresholds()
    {
        // Issue #14: "badge colors follow the thresholds from Settings". 100 days left: no warning with 90/30,
        // but First once the administrator raises the first threshold to 120.
        var expiry = Today.AddDays(100);

        Assert.Null(ExpiryAlertRules.GetLevel(expiry, Today, 90, 30));
        Assert.Equal(ExpiryAlertLevel.First, ExpiryAlertRules.GetLevel(expiry, Today, 120, 30));
    }

    [Theory]
    [InlineData(ExpiryAlertLevel.Expired)]
    [InlineData(ExpiryAlertLevel.Second)]
    [InlineData(ExpiryAlertLevel.First)]
    public void GetExpiryRange_ContainsExactlyTheDaysOfThatLevel(ExpiryAlertLevel level)
    {
        // The SQL filter (GetExpiryRange) and the badge (GetLevel) must agree on EVERY day: walk from 10 days in the past
        // to 10 days past the first threshold, and check that a day is inside the range exactly when GetLevel gives this
        // level. This covers all boundaries of all three levels at once.
        var (after, onOrBefore) = ExpiryAlertRules.GetExpiryRange(level, Today, First, Second);

        for (var daysLeft = -10; daysLeft <= First + 10; daysLeft++)
        {
            var expiry = Today.AddDays(daysLeft);
            var insideRange = (after is null || expiry > after) && expiry <= onOrBefore;
            var hasLevel = ExpiryAlertRules.GetLevel(expiry, Today, First, Second) == level;

            Assert.True(insideRange == hasLevel, $"Dan {daysLeft}: u rasponu = {insideRange}, nivo = {hasLevel}");
        }
    }

    [Theory]
    // second threshold not positive
    [InlineData(90, 0)]
    // thresholds swapped / equal
    [InlineData(30, 90)]
    [InlineData(30, 30)]
    public void InvalidThresholds_Throw(int first, int second)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ExpiryAlertRules.GetLevel(Today, Today, first, second));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ExpiryAlertRules.GetExpiryRange(ExpiryAlertLevel.First, Today, first, second));
    }

    [Fact]
    public void SetShelfLocation_TrimsText_AndEmptyClearsIt()
    {
        var batch = BatchEntity.Create(1, "A123", Today.AddDays(-30), Today.AddDays(400));
        var stock = StockItemEntity.Create(1, batch);

        stock.SetShelfLocation("  Regal B3  ");
        Assert.Equal("Regal B3", stock.ShelfLocation);

        // Only spaces and null both clear the location (stored as NULL, shown as "—").
        stock.SetShelfLocation("   ");
        Assert.Null(stock.ShelfLocation);

        stock.SetShelfLocation("Regal C1");
        stock.SetShelfLocation(null);
        Assert.Null(stock.ShelfLocation);

        // 51 characters: the entity's own guard (the validator returns the 400 before this in the API).
        Assert.Throws<MarketDomainException>(() => stock.SetShelfLocation(new string('x', 51)));
    }
}
