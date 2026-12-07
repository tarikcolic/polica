namespace Market.Application.Modules.Settings.Common;

/// <summary>
/// Polica (#11): reads the single AppSettings row. Registered as scoped in Market.Application/DependencyInjection.cs.
/// </summary>
/// <remarks>
/// Implemented in the Application layer (not Infrastructure): it needs nothing but IAppDbContext, which the
/// Application layer already sees. Only technical details (email, JWT, the current HTTP user) go to Infrastructure.
///
/// No caching, on purpose: the read is one row by its primary key, and without a cache a value the administrator
/// saves is used by the very next request, with no "stale cache" to explain. The daily job (#16) reads it once per run.
/// </remarks>
public sealed class AppSettingsService(IAppDbContext ctx) : IAppSettingsService
{
    public async Task<AppSettingsDto> GetAsync(CancellationToken ct)
    {
        // SELECT ... FROM AppSettings WHERE Id = 1. A projection: only the four columns, nothing tracked.
        var settings = await ctx.AppSettings
            .AsNoTracking()
            .Where(x => x.Id == AppSettingsEntity.SingletonId)
            .Select(x => new AppSettingsDto
            {
                ExpiryAlertFirstThresholdDays = x.ExpiryAlertFirstThresholdDays,
                ExpiryAlertSecondThresholdDays = x.ExpiryAlertSecondThresholdDays,
                MinShelfLifeOnReceiptDays = x.MinShelfLifeOnReceiptDays,
                TransferSuggestionLookbackDays = x.TransferSuggestionLookbackDays
            })
            .FirstOrDefaultAsync(ct);

        // The migration seeds the row, so this only happens if someone deleted it by hand. The application keeps
        // working with the same defaults the seed uses (AppSettingsEntity.Defaults); the next save recreates the row
        // (UpdateAppSettingsCommandHandler).
        return settings ?? new AppSettingsDto
        {
            ExpiryAlertFirstThresholdDays = AppSettingsEntity.Defaults.ExpiryAlertFirstThresholdDays,
            ExpiryAlertSecondThresholdDays = AppSettingsEntity.Defaults.ExpiryAlertSecondThresholdDays,
            MinShelfLifeOnReceiptDays = AppSettingsEntity.Defaults.MinShelfLifeOnReceiptDays,
            TransferSuggestionLookbackDays = AppSettingsEntity.Defaults.TransferSuggestionLookbackDays
        };
    }
}
