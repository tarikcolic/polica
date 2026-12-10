import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#12): types for /api/purchase-orders (PurchaseOrdersController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/**
 * Status of a purchase order. Corresponds to: PurchaseOrderStatus.cs. The API sends the enum as a NUMBER (no string
 * enum converter), so the values here must be the same numbers as in C#.
 */
export enum PurchaseOrderStatus {
  Draft = 1,
  Sent = 2,
  PartiallyReceived = 3,
  Received = 4,
  Cancelled = 5,
}

// === QUERIES (READ: administrator and manager) ===

/**
 * Query parameters for GET /api/purchase-orders. Corresponds to: ListPurchaseOrdersQuery.cs.
 * buildHttpParams() turns it into ?paging.page=1&paging.pageSize=10&status=2&createdFrom=2026-12-01 and leaves out
 * every filter that is null (= "all").
 */
export class ListPurchaseOrdersRequest extends BasePagedQuery {
  status?: PurchaseOrderStatus | null;
  /** Polica (#21): true = only open orders (Sent or PartiallyReceived), the dashboard's "Otvorene narudžbe" */
  open?: boolean | null;
  supplierId?: number | null;
  /** administrator only; the backend ignores it for a manager (always their own pharmacy) */
  pharmacyId?: number | null;
  /** creation day from, "yyyy-MM-dd" (toDateOnly), inclusive */
  createdFrom?: string | null;
  /** creation day to, "yyyy-MM-dd", inclusive */
  createdTo?: string | null;
}

/** One row of the list. Corresponds to: ListPurchaseOrdersQueryDto.cs */
export interface ListPurchaseOrdersQueryDto {
  id: number;
  /** e.g. "PO-2026-00042" */
  number: string;
  status: PurchaseOrderStatus;
  /** "AP-01 Apoteka Centar" (shown to the administrator) */
  pharmacyName: string;
  supplierName: string;
  /** UTC timestamp (ISO with "Z") */
  createdAtUtc: string;
  /** UTC timestamp of sending; null for a draft */
  orderedAt: string | null;
  /** calendar day "yyyy-MM-dd" */
  expectedAt: string;
  itemCount: number;
}

/** Paged response of GET /api/purchase-orders. */
export type ListPurchaseOrdersResponse = PageResult<ListPurchaseOrdersQueryDto>;

/** One line of the detail. Corresponds to: GetPurchaseOrderByIdQueryItemDto (in GetPurchaseOrderByIdQueryDto.cs) */
export interface GetPurchaseOrderByIdQueryItemDto {
  id: number;
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  orderedQuantity: number;
  /** 0 until goods arrive (#13) */
  receivedQuantity: number;
}

/** Response of GET /api/purchase-orders/{id}. Corresponds to: GetPurchaseOrderByIdQueryDto.cs */
export interface GetPurchaseOrderByIdQueryDto {
  id: number;
  number: string;
  status: PurchaseOrderStatus;
  pharmacyId: number;
  pharmacyName: string;
  supplierId: number;
  supplierName: string;
  createdByName: string;
  createdAtUtc: string;
  orderedAt: string | null;
  expectedAt: string;
  note: string | null;
  items: GetPurchaseOrderByIdQueryItemDto[];
  /** Polica (#13): goods receipt rows of this order, newest first (empty until goods arrive) */
  receipts: GetPurchaseOrderByIdQueryReceiptDto[];
}

/** Polica (#13): one goods receipt row on the detail page. Corresponds to: GetPurchaseOrderByIdQueryReceiptDto */
export interface GetPurchaseOrderByIdQueryReceiptDto {
  id: number;
  /** UTC timestamp */
  receivedAt: string;
  deliveryNoteNumber: string;
  medicationName: string;
  medicationStrength: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  quantity: number;
  /** KM per pack */
  unitCost: number;
  receivedByName: string;
}

// === COMMANDS (WRITE: the manager of the order's pharmacy) ===

/** One line of the create/update body. Corresponds to: PurchaseOrderItemInput.cs (no line id: matched by medication). */
export interface PurchaseOrderItemInput {
  medicationId: number;
  orderedQuantity: number;
}

/**
 * Body of POST /api/purchase-orders and PUT /api/purchase-orders/{id} (CreatePurchaseOrderCommand.cs and
 * UpdatePurchaseOrderCommand.cs have the same fields; the Id of PUT travels in the URL). No pharmacy and no number:
 * the backend takes the manager's own pharmacy and generates the number.
 */
export interface PurchaseOrderUpsertCommand {
  supplierId: number;
  /** "yyyy-MM-dd" (toDateOnly), today or later */
  expectedAt: string;
  note: string | null;
  /** the COMPLETE list of lines (PUT replaces them) */
  items: PurchaseOrderItemInput[];
}

// === GOODS RECEIPT (#13: a manager or pharmacist of the order's pharmacy) ===

/** One batch row of a receipt. Corresponds to: ReceiveGoodsRowInput (in ReceiveGoodsCommand.cs) */
export interface ReceiveGoodsRowInput {
  /** a line of THIS order */
  purchaseOrderItemId: number;
  lotNumber: string;
  /** "yyyy-MM-dd" (toDateOnly) */
  manufactureDate: string;
  /** "yyyy-MM-dd"; after the manufacture day and at least MinShelfLifeOnReceiptDays from today */
  expiryDate: string;
  quantity: number;
  /** KM per pack, up to 4 decimals */
  unitCost: number;
}

/** Body of POST /api/purchase-orders/{id}/receipts. Corresponds to: ReceiveGoodsCommand.cs */
export interface ReceiveGoodsCommand {
  deliveryNoteNumber: string;
  rows: ReceiveGoodsRowInput[];
}
