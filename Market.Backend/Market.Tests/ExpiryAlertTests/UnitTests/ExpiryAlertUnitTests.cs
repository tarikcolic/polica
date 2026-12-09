using Market.Domain.Common;
using Market.Domain.Entities.Stock;

namespace Market.Tests.ExpiryAlertTests.UnitTests;

/// <summary>
/// Polica (#16): the job's decision (ExpiryAlertRules.LevelToRaise) and the alert's life cycle (ExpiryAlertEntity),
/// tested directly in the Domain with a fixed "today".
/// </summary>
/// <remarks>
/// The REQUIRED boundary tests of issue #16 ("exactly the first threshold, the second threshold, 1 day, 0 days, past
/// expiry") are ExpiryAlertRulesUnitTests.GetLevel_AtTheBoundaries (StockTests/UnitTests), written in #14 because the
/// stock overview's badge uses the same GetLevel. The tests here cover what #16 adds on top: idempotency, no backfill,
/// changed thresholds, acknowledge and resolve.
/// </remarks>
public class ExpiryAlertUnitTests
{
    private static readonly DateOnly Today = new(2026, 12, 10);
    private static readonly DateTime Now = new(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);
    private const int First = 90;
    private const int Second = 30;

    // === LevelToRaise: what the job raises ===

    [Fact]
    public void NoAlertYet_RaisesTheCurrentLevel()
    {
        Assert.Equal(ExpiryAlertLevel.First, Raise(daysLeft: 60, []));
        Assert.Equal(ExpiryAlertLevel.Second, Raise(daysLeft: 20, [ExpiryAlertLevel.First]));
        Assert.Equal(ExpiryAlertLevel.Expired, Raise(daysLeft: 0, [ExpiryAlertLevel.First, ExpiryAlertLevel.Second]));
    }

    [Fact]
    public void LevelAlreadyRaised_RaisesNothing_SoASecondRunCreatesNoDuplicate()
    {
        // Issue #16: "running the job twice creates no duplicates".
        Assert.Null(Raise(daysLeft: 60, [ExpiryAlertLevel.First]));
        Assert.Null(Raise(daysLeft: 20, [ExpiryAlertLevel.First, ExpiryAlertLevel.Second]));
    }

    [Fact]
    public void SkippedLevel_IsNotBackfilled()
    {
        // First seen at 20 days (already Second): only Second, never also the First that was skipped.
        Assert.Equal(ExpiryAlertLevel.Second, Raise(daysLeft: 20, []));
    }

    [Fact]
    public void BeyondTheFirstThreshold_RaisesNothing()
    {
        Assert.Null(Raise(daysLeft: 91, []));
    }

    [Fact]
    public void ChangedThresholds_CountFromTheNextRun_AndKeepOldAlerts()
    {
        var expiry = Today.AddDays(100);

        // 90 / 30: 100 days left is no level yet.
        Assert.Null(ExpiryAlertRules.LevelToRaise(expiry, Today, 90, 30, []));

        // The administrator raises the first threshold to 120: the next run raises First for it.
        Assert.Equal(ExpiryAlertLevel.First, ExpiryAlertRules.LevelToRaise(expiry, Today, 120, 30, []));

        // Back to 90: the existing First alert is not touched (the job only adds), and nothing new is raised.
        Assert.Null(ExpiryAlertRules.LevelToRaise(expiry, Today, 90, 30, [ExpiryAlertLevel.First]));
    }

    // === The alert's life cycle ===

    [Fact]
    public void Raise_IsOpenAndUnacknowledged()
    {
        var alert = ExpiryAlertEntity.Raise(stockItemId: 7, ExpiryAlertLevel.Second, Now);

        Assert.Equal(7, alert.StockItemId);
        Assert.Equal(ExpiryAlertLevel.Second, alert.Level);
        Assert.Equal(Now, alert.CreatedAt);
        Assert.Null(alert.AcknowledgedAt);
        Assert.Equal(ExpiryAlertResolution.None, alert.Resolution);
    }

    [Fact]
    public void Acknowledge_SetsWhoAndWhen_AndCannotBeRepeated()
    {
        var alert = ExpiryAlertEntity.Raise(1, ExpiryAlertLevel.First, Now);

        alert.Acknowledge(userId: 5, Now.AddHours(2));

        Assert.Equal(5, alert.AcknowledgedById);
        Assert.Equal(Now.AddHours(2), alert.AcknowledgedAt);
        // A second click (or a colleague at the same moment) is a 409, and the first acknowledgement stays.
        Assert.Throws<MarketDomainException>(() => alert.Acknowledge(userId: 6, Now.AddHours(3)));
        Assert.Equal(5, alert.AcknowledgedById);
    }

    [Fact]
    public void Resolve_IsSetOnce_AndNeverBackToNone()
    {
        var alert = ExpiryAlertEntity.Raise(1, ExpiryAlertLevel.Expired, Now);

        Assert.Throws<MarketDomainException>(() => alert.Resolve(ExpiryAlertResolution.None));

        alert.Resolve(ExpiryAlertResolution.SoldOut);
        Assert.Equal(ExpiryAlertResolution.SoldOut, alert.Resolution);

        // The first route that emptied the shelf is the answer; a second one is refused.
        Assert.Throws<MarketDomainException>(() => alert.Resolve(ExpiryAlertResolution.WrittenOff));
        Assert.Equal(ExpiryAlertResolution.SoldOut, alert.Resolution);
    }

    private static ExpiryAlertLevel? Raise(int daysLeft, IReadOnlyCollection<ExpiryAlertLevel> existing) =>
        ExpiryAlertRules.LevelToRaise(Today.AddDays(daysLeft), Today, First, Second, existing);
}
