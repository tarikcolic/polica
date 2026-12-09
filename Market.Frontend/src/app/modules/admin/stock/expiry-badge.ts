import { ExpiryAlertLevel } from '../../../api-services/stock/stock-api.model';

/**
 * Polica (#14): how the "days left" badge of a batch looks (colour, icon, text). One place for it, so the table and the
 * alert level filter always agree, and the daily alerts (#16) can reuse the same look.
 *
 * The colour comes from the ALERT LEVEL the backend computed (ExpiryAlertRules.GetLevel with the thresholds from
 * Settings, #11), never from a day count written here. So when the administrator changes the first threshold from 90
 * to 120 days, a batch with 100 days left turns amber on the next load without any change in Angular
 * (issue #14: "badge colors follow the thresholds from Settings").
 *
 *   no level (further than the first threshold) → green  "123 d."
 *   First   (≤ first threshold, e.g. 90)        → amber  "75 d."
 *   Second  (≤ second threshold, e.g. 30)       → orange "12 d."
 *   Expired (0 days or less)                    → red    "Ističe danas" / "Istekla"
 *
 * The colour is never the only signal: the badge also has an icon and a text (accessibility, as fit-status-badge).
 */
export interface ExpiryBadge {
  /** CSS class in stock-batches.component.scss, e.g. "level-second" */
  cssClass: string;
  icon: string;
  /** translation key of the badge text, e.g. 'STOCK.DAYS_LEFT' */
  labelKey: string;
  /** parameters of the text, e.g. { days: 12 } */
  params: Record<string, number>;
  /** translation key of the tooltip that names the level */
  tooltipKey: string;
}

export function expiryBadge(daysLeft: number, level: ExpiryAlertLevel | null): ExpiryBadge {
  const params = { days: daysLeft };

  switch (level) {
    case ExpiryAlertLevel.Expired:
      return {
        cssClass: 'level-expired',
        icon: 'dangerous',
        // 0 days = the expiry day is today: already counted as expired (issue #16), but said precisely
        labelKey: daysLeft === 0 ? 'STOCK.EXPIRES_TODAY' : 'STOCK.EXPIRED',
        params,
        tooltipKey: 'STOCK.LEVEL.EXPIRED',
      };
    case ExpiryAlertLevel.Second:
      return { cssClass: 'level-second', icon: 'warning', labelKey: 'STOCK.DAYS_LEFT', params, tooltipKey: 'STOCK.LEVEL.SECOND' };
    case ExpiryAlertLevel.First:
      return { cssClass: 'level-first', icon: 'schedule', labelKey: 'STOCK.DAYS_LEFT', params, tooltipKey: 'STOCK.LEVEL.FIRST' };
    default:
      return { cssClass: 'level-ok', icon: 'check_circle', labelKey: 'STOCK.DAYS_LEFT', params, tooltipKey: 'STOCK.LEVEL.NONE' };
  }
}

/** The translation key part of a level: First → 'FIRST' (e.g. 'STOCK.LEVEL.FIRST'). */
export function levelName(level: ExpiryAlertLevel): string {
  return ExpiryAlertLevel[level].toUpperCase();
}

/** The levels in the order of the filter select (least to most urgent). */
export const EXPIRY_ALERT_LEVELS: ExpiryAlertLevel[] = [
  ExpiryAlertLevel.First,
  ExpiryAlertLevel.Second,
  ExpiryAlertLevel.Expired,
];
