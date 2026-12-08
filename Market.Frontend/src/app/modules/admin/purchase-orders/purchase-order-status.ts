import { PurchaseOrderStatus } from '../../../api-services/purchase-orders/purchase-orders-api.model';
import { FitStatusTone } from '../../shared/components/fit-status-badge/fit-status-badge.component';

/**
 * Polica (#12): how a purchase order status looks in the UI (badge color, icon, translated label). One place for it,
 * so the list, the detail page and the status filter always agree.
 *
 * The tones follow the table in fit-status-badge.component.ts (#5):
 *   Draft → neutral (nothing sent yet), Sent → info (waiting for the supplier),
 *   PartiallyReceived → warning (still open), Received → success, Cancelled → danger.
 */
interface StatusLook {
  tone: FitStatusTone;
  icon: string;
  /** translation key, e.g. 'PURCHASE_ORDERS.STATUS.DRAFT' (bs.json / en.json) */
  labelKey: string;
}

const LOOKS: Record<PurchaseOrderStatus, StatusLook> = {
  [PurchaseOrderStatus.Draft]: { tone: 'neutral', icon: 'edit_note', labelKey: 'PURCHASE_ORDERS.STATUS.DRAFT' },
  [PurchaseOrderStatus.Sent]: { tone: 'info', icon: 'send', labelKey: 'PURCHASE_ORDERS.STATUS.SENT' },
  [PurchaseOrderStatus.PartiallyReceived]: {
    tone: 'warning',
    icon: 'pending',
    labelKey: 'PURCHASE_ORDERS.STATUS.PARTIALLY_RECEIVED',
  },
  [PurchaseOrderStatus.Received]: { tone: 'success', icon: 'inventory', labelKey: 'PURCHASE_ORDERS.STATUS.RECEIVED' },
  [PurchaseOrderStatus.Cancelled]: { tone: 'danger', icon: 'block', labelKey: 'PURCHASE_ORDERS.STATUS.CANCELLED' },
};

/** All statuses in life-cycle order, for the status filter of the list. */
export const PURCHASE_ORDER_STATUSES: PurchaseOrderStatus[] = [
  PurchaseOrderStatus.Draft,
  PurchaseOrderStatus.Sent,
  PurchaseOrderStatus.PartiallyReceived,
  PurchaseOrderStatus.Received,
  PurchaseOrderStatus.Cancelled,
];

export function statusLook(status: PurchaseOrderStatus): StatusLook {
  return LOOKS[status];
}
