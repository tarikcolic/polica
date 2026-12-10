import { WriteOffStatus } from '../../../api-services/write-offs/write-offs-api.model';
import { FitStatusTone } from '../../shared/components/fit-status-badge/fit-status-badge.component';

/**
 * Polica (#20): how a write-off status looks in the UI (badge colour, icon, translated label). One place for it, so the
 * list and its status filter always agree (like transfer-status.ts, #18).
 *   Pending → warning (waits for the manager), Approved → danger (stock lost), Rejected → neutral (nothing happened).
 */
interface StatusLook {
  tone: FitStatusTone;
  icon: string;
  /** translation key, e.g. 'WRITE_OFFS.STATUS.PENDING' */
  labelKey: string;
}

const LOOKS: Record<WriteOffStatus, StatusLook> = {
  [WriteOffStatus.Pending]: { tone: 'warning', icon: 'hourglass_top', labelKey: 'WRITE_OFFS.STATUS.PENDING' },
  [WriteOffStatus.Approved]: { tone: 'danger', icon: 'delete_forever', labelKey: 'WRITE_OFFS.STATUS.APPROVED' },
  [WriteOffStatus.Rejected]: { tone: 'neutral', icon: 'block', labelKey: 'WRITE_OFFS.STATUS.REJECTED' },
};

/** All statuses in life-cycle order, for the status filter. */
export const WRITE_OFF_STATUSES: WriteOffStatus[] = [
  WriteOffStatus.Pending,
  WriteOffStatus.Approved,
  WriteOffStatus.Rejected,
];

export function writeOffStatusLook(status: WriteOffStatus): StatusLook {
  return LOOKS[status];
}
