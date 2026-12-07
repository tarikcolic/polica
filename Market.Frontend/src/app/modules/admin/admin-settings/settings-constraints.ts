/**
 * Polica (#11): limits of the settings, the same as the backend's AppSettingsEntity.Constraints (used by
 * UpdateAppSettingsCommandValidator and by the CHECK constraints of the AppSettings table). Every value must also be
 * at least 1. The form uses them as validators (message under the field) and as the inputs' min/max attributes.
 */
export const SETTINGS_CONSTRAINTS = {
  minDays: 1,
  expiryAlertFirstThresholdMaxDays: 365,
  minShelfLifeOnReceiptMaxDays: 1825,
  transferSuggestionLookbackMaxDays: 365,
} as const;
