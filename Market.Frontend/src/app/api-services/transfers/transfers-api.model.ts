import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#18, #19): types for /api/transfers (TransfersController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/**
 * Life cycle of a transfer. Corresponds to: Market.Domain/Entities/Transfers/StockTransferStatus.cs.
 * Sent over JSON as a NUMBER, so the values must stay the same on both sides.
 */
export enum StockTransferStatus {
  Requested = 1,
  Approved = 2,
  Rejected = 3,
  /** #19: the packs left the source and are "in transit" (off the source shelf, not yet on the destination's) */
  Shipped = 4,
  /** #19: the packs arrived in the destination */
  Received = 5,
  Cancelled = 6,
}

/** The two tabs of the transfers screen. Corresponds to: TransferDirection.cs (a query parameter, not stored). */
export enum TransferDirection {
  /** the pharmacy is the SOURCE: it requested, may cancel, and ships (#19) */
  Outgoing = 1,
  /** the pharmacy is the DESTINATION: it approves or rejects, and receives (#19) */
  Incoming = 2,
}

/**
 * Query parameters for GET /api/transfers. Corresponds to: ListStockTransfersQuery.cs.
 * buildHttpParams() leaves out every filter that is null (= no filter).
 */
export class ListStockTransfersRequest extends BasePagedQuery {
  direction?: TransferDirection | null;
  status?: StockTransferStatus | null;
  /** Polica (#21): true = only transfers in progress (Requested, Approved or Shipped), the dashboard card */
  inProgress?: boolean | null;
  /** administrator only; ignored for a manager or pharmacist */
  pharmacyId?: number | null;
}

/** One row of the transfers screen. Corresponds to: ListStockTransfersQueryDto.cs */
export interface ListStockTransfersQueryDto {
  id: number;
  status: StockTransferStatus;
  stockItemId: number;
  fromPharmacyId: number;
  /** "AP-01 Apoteka Centar" */
  fromPharmacyName: string;
  toPharmacyId: number;
  toPharmacyName: string;
  medicationName: string;
  medicationStrength: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  quantity: number;
  reason: string;
  /** UTC timestamp */
  requestedAt: string;
  requestedByName: string;
  /** UTC timestamp of the destination's decision (approve OR reject); null = not decided yet */
  approvedAt: string | null;
  /** who decided (approve OR reject) */
  approvedByName: string | null;
  rejectionNote: string | null;
  /** #19: UTC timestamp of the shipment; null = not shipped yet */
  shippedAt: string | null;
  /** #19: who shipped it (manager or pharmacist of the source) */
  shippedByName: string | null;
  /** #19: UTC timestamp of the receipt; null = not received yet */
  receivedAt: string | null;
  /** #19: who received it (manager or pharmacist of the destination) */
  receivedByName: string | null;
  /** days until the batch expires today (0 = today, negative = expired) */
  daysLeft: number;
}

/** Paged response of GET /api/transfers. */
export type ListStockTransfersResponse = PageResult<ListStockTransfersQueryDto>;

/** Response of GET /api/transfers/source/{stockItemId} (step 1 of the stepper). Corresponds to: GetTransferSourceQueryDto.cs */
export interface GetTransferSourceQueryDto {
  stockItemId: number;
  /** the source pharmacy (left out of the destination list) */
  pharmacyId: number;
  pharmacyName: string;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  /** 0 = expires today, negative = expired */
  daysLeft: number;
  isRecalled: boolean;
  /** packs on the shelf */
  quantity: number;
  /** packs already promised to open transfers (Requested or Approved) */
  openTransferQuantity: number;
  /** quantity − openTransferQuantity: the maximum of the quantity field */
  availableQuantity: number;
  /** not expired, not recalled, at least one pack available */
  canBeMoved: boolean;
}

/** Body of POST /api/transfers. Corresponds to: RequestStockTransferCommand.cs */
export interface RequestStockTransferCommand {
  stockItemId: number;
  toPharmacyId: number;
  quantity: number;
  reason: string;
}

/** Body of POST /api/transfers/{id}/reject. Corresponds to: RejectStockTransferCommand.cs (Id comes from the route). */
export interface RejectStockTransferCommand {
  rejectionNote: string;
}
