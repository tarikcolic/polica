namespace Market.Application.Modules.Settings.Commands.Update;

/// <summary>
/// Polica (#11): request body of PUT api/settings. Replaces all four settings at once (administrator only).
/// </summary>
/// <remarks>
/// No Id: there is only one row. MediatR runs <see cref="UpdateAppSettingsCommandValidator"/> (every rule here only
/// compares the request's own numbers) and then <see cref="UpdateAppSettingsCommandHandler"/>.
/// </remarks>
public sealed class UpdateAppSettingsCommand : IRequest<Unit>
{
    /// <summary>1 to 365.</summary>
    public required int ExpiryAlertFirstThresholdDays { get; set; }

    /// <summary>At least 1 and smaller than <see cref="ExpiryAlertFirstThresholdDays"/>.</summary>
    public required int ExpiryAlertSecondThresholdDays { get; set; }

    /// <summary>1 to 1825.</summary>
    public required int MinShelfLifeOnReceiptDays { get; set; }

    /// <summary>1 to 365.</summary>
    public required int TransferSuggestionLookbackDays { get; set; }
}
