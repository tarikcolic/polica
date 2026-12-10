namespace Market.Infrastructure.Database.Seeders;

/// <summary>
/// Polica (#22): the clock the demo seeder moves through the past. The seeder "plays" a year of pharmacy work (orders,
/// receipts, dispenses, transfers, write-offs) in time order, and before every step it sets this clock to the moment of
/// that step, e.g. "62 days ago, 10:15 in Sarajevo".
/// </summary>
/// <remarks>
/// Why a clock and not just dates passed to the entities: the entity methods take their business times as parameters
/// (OrderedAt, DispensedAt, ApprovedAt…), but the audit column CreatedAtUtc is filled by DatabaseContext from ITS
/// TimeProvider when SaveChangesAsync runs. The seeder creates its own DatabaseContext with this clock, so every row
/// is "created" at the moment of its step, exactly as if a user had done it then, and no production code has to
/// know about the seeder.
/// The time zone is the application's (Sarajevo, from AppTimeProvider), so "today" (GetLocalNow) is the same as in
/// the API.
/// </remarks>
public sealed class SeedClock(TimeZoneInfo zone) : TimeProvider
{
    private DateTimeOffset _now = DateTimeOffset.UtcNow;

    /// <summary>The application's time zone: GetLocalNow and the "today" of the steps use it.</summary>
    public override TimeZoneInfo LocalTimeZone => zone;

    /// <summary>The moment the clock was last set to.</summary>
    public override DateTimeOffset GetUtcNow() => _now;

    /// <summary>
    /// Moves the clock to a Sarajevo wall-clock moment, e.g. (12.11.2026., 10:15) → 2026-11-12 09:15 UTC in winter.
    /// Returns that moment in UTC, for the entity methods that take a UTC time.
    /// </summary>
    public DateTime SetLocal(DateOnly day, int hour, int minute)
    {
        var utc = TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(new TimeOnly(hour, minute)), zone);
        _now = new DateTimeOffset(utc, TimeSpan.Zero);
        return utc;
    }
}
