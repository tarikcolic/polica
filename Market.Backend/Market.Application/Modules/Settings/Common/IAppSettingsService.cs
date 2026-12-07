namespace Market.Application.Modules.Settings.Common;

/// <summary>
/// Polica (#11): the one way handlers read the business settings, e.g.
/// <c>var settings = await appSettings.GetAsync(ct); if (daysLeft &lt; settings.MinShelfLifeOnReceiptDays) ...</c>
/// </summary>
/// <remarks>
/// Used by the goods receipt (#13), the daily expiry alert job (#16) and the transfer suggestion (#17). Those handlers
/// depend on this interface instead of querying the AppSettings table themselves, so the "single row, Id = 1" detail
/// and the fallback to the defaults live in one place, and a unit test can hand them fixed values.
/// </remarks>
public interface IAppSettingsService
{
    /// <summary>The current settings, read from the database on every call (see AppSettingsService for why).</summary>
    Task<AppSettingsDto> GetAsync(CancellationToken ct);
}
