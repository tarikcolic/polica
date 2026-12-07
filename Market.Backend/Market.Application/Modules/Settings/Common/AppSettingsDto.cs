namespace Market.Application.Modules.Settings.Common;

/// <summary>
/// Polica (#11): the four business settings as plain values. Returned by GET api/settings and by
/// <see cref="IAppSettingsService"/> to the handlers that need a setting (#13 goods receipt, #16 expiry alerts,
/// #17 transfer suggestion). A DTO, so the entity never leaves the Application layer.
/// </summary>
public sealed class AppSettingsDto
{
    /// <summary>First expiry warning, days before expiry (default 90).</summary>
    public required int ExpiryAlertFirstThresholdDays { get; init; }

    /// <summary>Second, more urgent expiry warning, days before expiry (default 30); always below the first.</summary>
    public required int ExpiryAlertSecondThresholdDays { get; init; }

    /// <summary>Minimum remaining shelf life of a received batch, in days (default 180).</summary>
    public required int MinShelfLifeOnReceiptDays { get; init; }

    /// <summary>How many past days of dispensing the transfer suggestion looks at (default 30).</summary>
    public required int TransferSuggestionLookbackDays { get; init; }
}
