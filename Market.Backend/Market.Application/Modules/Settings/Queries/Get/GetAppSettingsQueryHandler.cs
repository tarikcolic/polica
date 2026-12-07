using Market.Application.Modules.Settings.Common;

namespace Market.Application.Modules.Settings.Queries.Get;

/// <summary>
/// Polica (#11): returns the settings through <see cref="IAppSettingsService"/>, the same service the other handlers
/// use, so the settings page always shows exactly what the rest of the application works with.
/// </summary>
public sealed class GetAppSettingsQueryHandler(IAppSettingsService appSettings)
    : IRequestHandler<GetAppSettingsQuery, AppSettingsDto>
{
    public Task<AppSettingsDto> Handle(GetAppSettingsQuery request, CancellationToken ct)
    {
        return appSettings.GetAsync(ct);
    }
}
