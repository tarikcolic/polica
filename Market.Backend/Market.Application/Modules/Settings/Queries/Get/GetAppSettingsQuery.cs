using Market.Application.Modules.Settings.Common;

namespace Market.Application.Modules.Settings.Queries.Get;

/// <summary>
/// Polica (#11): GET api/settings. The current business settings.
/// </summary>
/// <remarks>
/// Every logged-in role may read them (issue #11): later forms need a value for their own validation, e.g. the goods
/// receipt form (#13, pharmacist) warns about an expiry date closer than MinShelfLifeOnReceiptDays. Only the
/// administrator may change them (UpdateAppSettingsCommand).
/// </remarks>
public sealed class GetAppSettingsQuery : IRequest<AppSettingsDto>
{
}
