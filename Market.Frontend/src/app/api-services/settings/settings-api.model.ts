/**
 * Polica (#11): types for /api/settings (SettingsController.cs).
 */

/**
 * The four business settings. Response of GET /api/settings and body of PUT /api/settings.
 * Corresponds to: AppSettingsDto.cs (GET) and UpdateAppSettingsCommand.cs (PUT), which have the same fields.
 */
export interface AppSettingsDto {
  /** first expiry warning, days before expiry (1-365, default 90) */
  expiryAlertFirstThresholdDays: number;
  /** second, more urgent warning (at least 1 and below the first, default 30) */
  expiryAlertSecondThresholdDays: number;
  /** minimum remaining shelf life of a received batch, in days (1-1825, default 180) */
  minShelfLifeOnReceiptDays: number;
  /** past days of dispensing the transfer suggestion looks at (1-365, default 30) */
  transferSuggestionLookbackDays: number;
}
