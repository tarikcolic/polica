namespace Market.Application.Modules.Settings.Commands.Update;

/// <summary>
/// Polica (#11): the rules of issue #11 (plus the lookback limit, see AppSettingsEntity.Constraints).
/// A failure → 400 "validation.error" with a field error per property, shown under the matching field.
/// </summary>
/// <remarks>
/// All rules are here, in the validator, because each one only looks at the request itself (no database). The same
/// rules exist as CHECK constraints in the database (AppSettingsEntityConfiguration) as the last guard, and in the
/// Angular form so the user sees them before saving.
/// </remarks>
public sealed class UpdateAppSettingsCommandValidator : AbstractValidator<UpdateAppSettingsCommand>
{
    public UpdateAppSettingsCommandValidator()
    {
        RuleFor(x => x.ExpiryAlertFirstThresholdDays)
            .InclusiveBetween(1, AppSettingsEntity.Constraints.ExpiryAlertFirstThresholdMaxDays)
            .WithMessage($"Prvi prag mora biti između 1 i {AppSettingsEntity.Constraints.ExpiryAlertFirstThresholdMaxDays} dana.");

        // Cross-field rule: the second ("more urgent") warning must come LATER, i.e. closer to expiry, than the first.
        // The error goes on the second threshold, the field the form shows it under. Cascade.Stop: a value of 0 gets
        // the "> 0" message only.
        // The comparison runs only when the first threshold is valid itself (ApplyConditionTo.CurrentValidator = the
        // When applies to LessThan only): "second must be smaller than first" next to "first must be 1-365" would
        // point the user at the wrong field.
        RuleFor(x => x.ExpiryAlertSecondThresholdDays)
            .Cascade(CascadeMode.Stop)
            .GreaterThan(0).WithMessage("Drugi prag mora biti veći od 0.")
            .LessThan(x => x.ExpiryAlertFirstThresholdDays)
            .WithMessage("Drugi prag mora biti manji od prvog (drugo upozorenje dolazi bliže isteku).")
            .When(x => x.ExpiryAlertFirstThresholdDays is > 0 and <= AppSettingsEntity.Constraints.ExpiryAlertFirstThresholdMaxDays,
                ApplyConditionTo.CurrentValidator);

        RuleFor(x => x.MinShelfLifeOnReceiptDays)
            .InclusiveBetween(1, AppSettingsEntity.Constraints.MinShelfLifeOnReceiptMaxDays)
            .WithMessage($"Minimalni rok mora biti između 1 i {AppSettingsEntity.Constraints.MinShelfLifeOnReceiptMaxDays} dana.");

        RuleFor(x => x.TransferSuggestionLookbackDays)
            .InclusiveBetween(1, AppSettingsEntity.Constraints.TransferSuggestionLookbackMaxDays)
            .WithMessage($"Period mora biti između 1 i {AppSettingsEntity.Constraints.TransferSuggestionLookbackMaxDays} dana.");
    }
}
