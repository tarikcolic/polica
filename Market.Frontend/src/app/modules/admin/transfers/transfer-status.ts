import { StockTransferStatus } from '../../../api-services/transfers/transfers-api.model';
import { FitStatusTone } from '../../shared/components/fit-status-badge/fit-status-badge.component';

/**
 * Polica (#18): how a transfer status looks in the UI (badge colour, icon, translated label). One place for it, so the
 * list and the status filter always agree (like purchase-order-status.ts, #12).
 *
 * The tones follow the table in fit-status-badge.component.ts (#5):
 *   Requested → info (waiting for the destination), Approved → warning (accepted, still to be shipped),
 *   Shipped → info (on the way, #19), Received → success, Rejected and Cancelled → danger / neutral.
 */
interface StatusLook {
  tone: FitStatusTone;
  icon: string;
  /** translation key, e.g. 'TRANSFERS.STATUS.REQUESTED' (bs.json / en.json) */
  labelKey: string;
}

const LOOKS: Record<StockTransferStatus, StatusLook> = {
  [StockTransferStatus.Requested]: { tone: 'info', icon: 'hourglass_top', labelKey: 'TRANSFERS.STATUS.REQUESTED' },
  [StockTransferStatus.Approved]: { tone: 'warning', icon: 'thumb_up', labelKey: 'TRANSFERS.STATUS.APPROVED' },
  [StockTransferStatus.Rejected]: { tone: 'danger', icon: 'thumb_down', labelKey: 'TRANSFERS.STATUS.REJECTED' },
  [StockTransferStatus.Shipped]: { tone: 'info', icon: 'local_shipping', labelKey: 'TRANSFERS.STATUS.SHIPPED' },
  [StockTransferStatus.Received]: { tone: 'success', icon: 'inventory', labelKey: 'TRANSFERS.STATUS.RECEIVED' },
  [StockTransferStatus.Cancelled]: { tone: 'neutral', icon: 'block', labelKey: 'TRANSFERS.STATUS.CANCELLED' },
};

/** All statuses in life-cycle order, for the status filter of the list. */
export const TRANSFER_STATUSES: StockTransferStatus[] = [
  StockTransferStatus.Requested,
  StockTransferStatus.Approved,
  StockTransferStatus.Shipped,
  StockTransferStatus.Received,
  StockTransferStatus.Rejected,
  StockTransferStatus.Cancelled,
];

export function transferStatusLook(status: StockTransferStatus): StatusLook {
  return LOOKS[status];
}
