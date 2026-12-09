import { DispenseType } from '../../../api-services/dispenses/dispenses-api.model';
import { FitStatusTone } from '../../shared/components/fit-status-badge/fit-status-badge.component';

/**
 * Polica (#15): how a dispense type looks in the UI (badge tone, icon, translated label). One place for it, so the
 * history list, the detail page, the type filter and the form's toggle always agree (like purchase-order-status.ts, #12).
 *   Prescription   → info  (a document with a prescription number)
 *   OverTheCounter → neutral
 */
interface DispenseTypeLook {
  tone: FitStatusTone;
  icon: string;
  /** translation key, e.g. 'DISPENSES.TYPE.PRESCRIPTION' (bs.json / en.json) */
  labelKey: string;
}

const LOOKS: Record<DispenseType, DispenseTypeLook> = {
  [DispenseType.Prescription]: { tone: 'info', icon: 'description', labelKey: 'DISPENSES.TYPE.PRESCRIPTION' },
  [DispenseType.OverTheCounter]: { tone: 'neutral', icon: 'storefront', labelKey: 'DISPENSES.TYPE.OVER_THE_COUNTER' },
};

/** Both types, for the type filter of the history and the toggle of the form. */
export const DISPENSE_TYPES: DispenseType[] = [DispenseType.Prescription, DispenseType.OverTheCounter];

export function dispenseTypeLook(type: DispenseType): DispenseTypeLook {
  return LOOKS[type];
}
