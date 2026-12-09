import { ExpiryAlertResolution } from '../../../api-services/expiry-alerts/expiry-alerts-api.model';
import { FitStatusTone } from '../../shared/components/fit-status-badge/fit-status-badge.component';

/**
 * Polica (#16): how the RESOLUTION of an alert looks (badge tone, icon, label), in one place like
 * purchase-order-status.ts (#12). Shown only for a resolved alert (None = still open, no badge).
 *   SoldOut     → success (the packs went to patients, #15)
 *   Transferred → info    (moved to another pharmacy, #19)
 *   WrittenOff  → neutral (written off as a loss, #20)
 */
interface ResolutionLook {
  tone: FitStatusTone;
  icon: string;
  /** translation key, e.g. 'EXPIRY_ALERTS.RESOLUTION.SOLD_OUT' */
  labelKey: string;
}

const LOOKS: Record<Exclude<ExpiryAlertResolution, ExpiryAlertResolution.None>, ResolutionLook> = {
  [ExpiryAlertResolution.SoldOut]: { tone: 'success', icon: 'shopping_bag', labelKey: 'EXPIRY_ALERTS.RESOLUTION.SOLD_OUT' },
  [ExpiryAlertResolution.Transferred]: { tone: 'info', icon: 'local_shipping', labelKey: 'EXPIRY_ALERTS.RESOLUTION.TRANSFERRED' },
  [ExpiryAlertResolution.WrittenOff]: { tone: 'neutral', icon: 'delete_sweep', labelKey: 'EXPIRY_ALERTS.RESOLUTION.WRITTEN_OFF' },
};

/** The look of a resolved alert, or null for an open one (Resolution None). */
export function resolutionLook(resolution: ExpiryAlertResolution): ResolutionLook | null {
  return resolution === ExpiryAlertResolution.None ? null : LOOKS[resolution];
}
