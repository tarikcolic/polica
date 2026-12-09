using Market.Domain.Entities.Stock;

namespace Market.Tests.TransferSuggestionTests.UnitTests;

/// <summary>
/// Polica (#17): the estimate of how many packs a destination pharmacy sells before the batch expires
/// (TransferSuggestionRules.EstimatedSellThrough, Domain): consumption / lookbackDays * daysUntilExpiry, rounded down.
/// Pure function, fixed numbers; the SQL part (which pharmacies, their consumption) is in the integration tests.
/// </summary>
public class TransferSuggestionRulesUnitTests
{
    [Theory]
    // 12 packs in 30 days = 0.4 a day; 45 days left → exactly 18
    [InlineData(12, 30, 45, 18)]
    // 7 packs in 30 days, 20 days left = 4.67 → 4 (rounded DOWN: only whole packs are sold for sure)
    [InlineData(7, 30, 20, 4)]
    // multiplication before division: 12 / 30 would be 0 in integer division, 12 * 5 / 30 = 2
    [InlineData(12, 30, 5, 2)]
    // a pharmacy with very little demand: 1 pack in 30 days, 10 days left = 0.33 → 0
    [InlineData(1, 30, 10, 0)]
    // the batch lasts longer than the look-back period: 30 packs in 30 days, 90 days left → 90
    [InlineData(30, 30, 90, 90)]
    // a different look-back period from Settings: 14 packs in 7 days = 2 a day, 10 days left → 20
    [InlineData(14, 7, 10, 20)]
    public void EstimatedSellThrough_IsDailyConsumptionTimesDaysLeft_RoundedDown(
        int consumption, int lookbackDays, int daysUntilExpiry, int expected)
    {
        Assert.Equal(expected, TransferSuggestionRules.EstimatedSellThrough(consumption, lookbackDays, daysUntilExpiry));
    }

    [Theory]
    // expires today: 0 days left already counts as expired (the same rule as the red badge, ExpiryAlertRules)
    [InlineData(0)]
    // expired three days ago
    [InlineData(-3)]
    public void EstimatedSellThrough_ExpiredBatch_IsZero(int daysUntilExpiry)
    {
        Assert.Equal(0, TransferSuggestionRules.EstimatedSellThrough(50, 30, daysUntilExpiry));
    }

    [Fact]
    public void EstimatedSellThrough_NoConsumption_IsZero()
    {
        Assert.Equal(0, TransferSuggestionRules.EstimatedSellThrough(0, 30, 60));
    }

    [Fact]
    public void EstimatedSellThrough_LargeNumbers_DoNotOverflow()
    {
        // 2 000 000 × 3 650 = 7.3 billion does not fit in an int; the product is a long, so the result is still right.
        Assert.Equal(243_333_333, TransferSuggestionRules.EstimatedSellThrough(2_000_000, 30, 3_650));

        // Absurd input whose result itself is larger than an int: capped instead of wrapping around to a negative number.
        Assert.Equal(int.MaxValue, TransferSuggestionRules.EstimatedSellThrough(int.MaxValue, 1, 2));
    }

    [Theory]
    // a look-back period of 0 would divide by zero; Settings never allows it, so this is a wrong call
    [InlineData(10, 0)]
    [InlineData(10, -30)]
    // a negative consumption cannot come from a SUM of positive quantities
    [InlineData(-1, 30)]
    public void EstimatedSellThrough_InvalidInput_Throws(int consumption, int lookbackDays)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TransferSuggestionRules.EstimatedSellThrough(consumption, lookbackDays, 30));
    }
}
