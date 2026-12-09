namespace Market.Domain.Entities.Stock;

/// <summary>
/// Polica (#14, rules from #16): days left until expiry and the alert level, as pure functions (no database, no clock,
/// no state). "Today" and the two thresholds are passed in, so the unit tests (ExpiryAlertRulesUnitTests) can check
/// every boundary with fixed values and the result never depends on when the test runs.
/// </summary>
/// <remarks>
/// Who uses what:
/// <list type="bullet">
/// <item><see cref="DaysLeft"/> and <see cref="GetLevel"/>: the stock overview (#14) fills the "days left" column and
/// the badge colour of each row on the page; the daily alert job (#16) decides which ExpiryAlert to create.</item>
/// <item><see cref="GetExpiryRange"/>: the "alert level" FILTER of the stock overview. A filter has to run in SQL (so
/// paging and counting are right), and SQL cannot call <see cref="GetLevel"/>; so the level is turned into the range of
/// expiry dates it covers, which SQL can compare (<c>ExpiryDate &gt; @after AND ExpiryDate &lt;= @onOrBefore</c>).
/// Both methods are written next to each other so the two definitions cannot drift apart.</item>
/// </list>
/// The thresholds come from Settings (#11, IAppSettingsService), which already guarantees 0 &lt; second &lt; first.
/// </remarks>
public static class ExpiryAlertRules
{
    /// <summary>
    /// Whole days from <paramref name="today"/> to <paramref name="expiryDate"/>: 1 = expires tomorrow, 0 = expires
    /// today, negative = already expired (-3 = expired three days ago).
    /// </summary>
    /// <remarks>
    /// DayNumber is the number of days since 01.01.0001., so the difference of two DayNumbers is the difference in days,
    /// with no time of day and no time zone involved (both values are calendar dates; "today" is already the Sarajevo
    /// date, see TimeProvider.GetToday() in Market.Application).
    /// </remarks>
    public static int DaysLeft(DateOnly expiryDate, DateOnly today) => expiryDate.DayNumber - today.DayNumber;

    /// <summary>
    /// The alert level of a batch (issue #16, "Level calculation"):
    /// <code>
    /// daysLeft &lt;= 0               → Expired
    /// daysLeft &lt;= secondThreshold → Second
    /// daysLeft &lt;= firstThreshold  → First
    /// otherwise                   → null (no warning)
    /// </code>
    /// Example with the defaults 90 / 30: 91 days → null, 90 → First, 31 → First, 30 → Second, 1 → Second, 0 → Expired.
    /// </summary>
    /// <remarks>
    /// The checks go from the most urgent to the least urgent, so the first one that matches wins: 20 days is both
    /// "≤ 30" and "≤ 90", and must be Second, not First.
    /// "≤ 0 is Expired" means a batch whose expiry day is TODAY is already shown as expired (red) on the stock overview.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The thresholds are not 0 &lt; second &lt; first.</exception>
    public static ExpiryAlertLevel? GetLevel(
        DateOnly expiryDate, DateOnly today, int firstThresholdDays, int secondThresholdDays)
    {
        EnsureValidThresholds(firstThresholdDays, secondThresholdDays);

        var daysLeft = DaysLeft(expiryDate, today);

        if (daysLeft <= 0)
            return ExpiryAlertLevel.Expired;

        if (daysLeft <= secondThresholdDays)
            return ExpiryAlertLevel.Second;

        if (daysLeft <= firstThresholdDays)
            return ExpiryAlertLevel.First;

        return null;
    }

    /// <summary>
    /// The expiry dates that have the given level today, as <c>ExpiresAfter &lt; ExpiryDate &lt;= ExpiresOnOrBefore</c>
    /// (<c>ExpiresAfter</c> null = no lower limit). The mirror image of <see cref="GetLevel"/>, for SQL filters.
    /// </summary>
    /// <remarks>
    /// Example, today 10.12.2026., thresholds 90 / 30:
    /// <code>
    /// Expired → ExpiryDate &lt;= 10.12.2026.                          (days left ≤ 0)
    /// Second  → 10.12.2026. &lt; ExpiryDate &lt;= 09.01.2027. (today+30)   (1 … 30 days)
    /// First   → 09.01.2027. &lt; ExpiryDate &lt;= 10.03.2027. (today+90)   (31 … 90 days)
    /// </code>
    /// The lower limit of each level is the upper limit of the more urgent one, so every date belongs to exactly one
    /// range (or to none, when it is further away than the first threshold).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">Unknown level, or thresholds that are not 0 &lt; second &lt; first.</exception>
    public static (DateOnly? ExpiresAfter, DateOnly ExpiresOnOrBefore) GetExpiryRange(
        ExpiryAlertLevel level, DateOnly today, int firstThresholdDays, int secondThresholdDays)
    {
        EnsureValidThresholds(firstThresholdDays, secondThresholdDays);

        return level switch
        {
            ExpiryAlertLevel.Expired => (null, today),
            ExpiryAlertLevel.Second => (today, today.AddDays(secondThresholdDays)),
            ExpiryAlertLevel.First => (today.AddDays(secondThresholdDays), today.AddDays(firstThresholdDays)),
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Nepoznat nivo upozorenja.")
        };
    }

    /// <summary>
    /// Polica (#16): the level the daily job must RAISE an alert for now, or null = nothing to do. It is the current
    /// level (<see cref="GetLevel"/>), but only if the stock item has no alert for that level yet.
    /// </summary>
    /// <remarks>
    /// Rules of issue #16 that this one function decides, so the unit tests can check them without a database:
    /// <list type="bullet">
    /// <item>no duplicates: running the job twice raises nothing the second time (the level is already in
    /// <paramref name="existingLevels"/>; the unique index (StockItemId, Level) is the database's guard on top);</item>
    /// <item>only the CURRENT level, no backfill: a batch that is already at Second when it is first seen (e.g. the job
    /// was off for weeks) gets only a Second alert, not also the First one it skipped;</item>
    /// <item>changed thresholds count from the next run on, and never remove an alert: the job only ever adds.</item>
    /// </list>
    /// Example with 90 / 30: 75 days left and no alerts → First; 75 days and [First] → null; 20 days and [First] →
    /// Second; 20 days and [] → Second (First is not backfilled); 200 days → null.
    /// </remarks>
    /// <param name="expiryDate">Expiry day of the stock item's batch.</param>
    /// <param name="today">Today in Sarajevo.</param>
    /// <param name="firstThresholdDays">From Settings (#11).</param>
    /// <param name="secondThresholdDays">From Settings (#11).</param>
    /// <param name="existingLevels">The levels this stock item already has an alert for (any state).</param>
    public static ExpiryAlertLevel? LevelToRaise(
        DateOnly expiryDate,
        DateOnly today,
        int firstThresholdDays,
        int secondThresholdDays,
        IReadOnlyCollection<ExpiryAlertLevel> existingLevels)
    {
        var level = GetLevel(expiryDate, today, firstThresholdDays, secondThresholdDays);

        return level is { } current && !existingLevels.Contains(current) ? current : null;
    }

    /// <summary>
    /// The Settings validator (#11) already enforces 0 &lt; second &lt; first; this is the function's own guard, so a
    /// wrong call (e.g. the two thresholds swapped) fails loudly instead of quietly giving wrong levels.
    /// </summary>
    private static void EnsureValidThresholds(int firstThresholdDays, int secondThresholdDays)
    {
        if (secondThresholdDays <= 0)
            throw new ArgumentOutOfRangeException(nameof(secondThresholdDays), "Drugi prag mora biti veći od 0.");

        if (firstThresholdDays <= secondThresholdDays)
            throw new ArgumentOutOfRangeException(nameof(firstThresholdDays), "Prvi prag mora biti veći od drugog.");
    }
}
