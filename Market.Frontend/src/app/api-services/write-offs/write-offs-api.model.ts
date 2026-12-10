import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#20): types for /api/write-offs (WriteOffsController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/**
 * Life cycle of a write-off. Corresponds to: Market.Domain/Entities/WriteOffs/WriteOffStatus.cs.
 * Sent over JSON as a NUMBER, so the values must stay the same on both sides.
 */
export enum WriteOffStatus {
  /** proposed, waiting for the manager; stock unchanged */
  Pending = 1,
  /** approved: the packs left the shelf, the loss is valued */
  Approved = 2,
  /** rejected with a note; stock unchanged */
  Rejected = 3,
}

/** Query parameters for GET /api/write-offs. Corresponds to: ListWriteOffsQuery.cs (null = no filter). */
export class ListWriteOffsRequest extends BasePagedQuery {
  status?: WriteOffStatus | null;
  /** administrator only; ignored for a manager or pharmacist */
  pharmacyId?: number | null;
}

/** One row of the write-offs screen. Corresponds to: ListWriteOffsQueryDto.cs */
export interface ListWriteOffsQueryDto {
  id: number;
  status: WriteOffStatus;
  stockItemId: number;
  pharmacyId: number;
  /** "AP-01 Apoteka Centar" */
  pharmacyName: string;
  medicationName: string;
  medicationStrength: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  /** days until the batch expires today (0 = today, negative = expired) */
  daysLeft: number;
  quantity: number;
  /** packs on the shelf NOW (the approval modal warns when it is less than quantity) */
  stockQuantity: number;
  reasonName: string;
  note: string | null;
  /** UTC timestamp */
  requestedAt: string;
  requestedByName: string;
  /** UTC timestamp of the manager's decision (approve OR reject); null while pending */
  approvedAt: string | null;
  approvedByName: string | null;
  rejectionNote: string | null;
  /** the stock item's average cost per pack now (KM): the approval modal multiplies it by quantity */
  currentUnitCost: number;
  /** the cost frozen at approval; null while pending or after a rejection */
  unitCostSnapshot: number | null;
  /** quantity × unitCostSnapshot for an approved write-off (KM); null otherwise */
  loss: number | null;
}

/** Paged response of GET /api/write-offs. */
export type ListWriteOffsResponse = PageResult<ListWriteOffsQueryDto>;

/** Response of GET /api/write-offs/source/{stockItemId} (the propose dialog). Corresponds to: GetWriteOffSourceQueryDto.cs */
export interface GetWriteOffSourceQueryDto {
  stockItemId: number;
  pharmacyId: number;
  pharmacyName: string;
  medicationName: string;
  medicationStrength: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  /** 0 = expires today, negative = expired */
  daysLeft: number;
  isRecalled: boolean;
  /** packs on the shelf */
  quantity: number;
  /** packs already proposed in other pending write-offs */
  pendingWriteOffQuantity: number;
  /** quantity − pendingWriteOffQuantity: the maximum of the quantity field */
  availableQuantity: number;
  /** current average cost per pack (KM): only an estimate, the real loss uses the cost at approval */
  averageUnitCost: number;
}

/** Body of POST /api/write-offs. Corresponds to: ProposeWriteOffCommand.cs */
export interface ProposeWriteOffCommand {
  stockItemId: number;
  writeOffReasonId: number;
  quantity: number;
  /** required when the reason has requiresNote */
  note: string | null;
}

/** Body of POST /api/write-offs/{id}/reject. Corresponds to: RejectWriteOffCommand.cs (Id comes from the route). */
export interface RejectWriteOffCommand {
  rejectionNote: string;
}

/**
 * Query parameters for GET /api/write-offs/losses. Corresponds to: GetLossReportQuery.cs.
 * The months are sent as "yyyy-MM-01" (only year and month count); null = the backend's default (the last 12 months).
 */
export class LossReportRequest extends BasePagedQuery {
  fromMonth?: string | null;
  toMonth?: string | null;
  /** administrator only */
  pharmacyId?: number | null;
  writeOffReasonId?: number | null;
}

/** One approved write-off in the loss report. Corresponds to: LossReportRowDto (GetLossReportQueryDto.cs). */
export interface LossReportRowDto {
  id: number;
  /** UTC timestamp of the approval = the moment of the loss */
  approvedAt: string;
  pharmacyName: string;
  medicationName: string;
  medicationStrength: string;
  lotNumber: string;
  expiryDate: string;
  reasonName: string;
  note: string | null;
  quantity: number;
  /** cost per pack frozen at approval (KM) */
  unitCost: number;
  /** quantity × unitCost (KM) */
  loss: number;
  requestedByName: string;
  approvedByName: string;
}

/** Response of GET /api/write-offs/losses: one page of rows and the totals of the WHOLE filter. Corresponds to: GetLossReportQueryDto.cs */
export interface GetLossReportQueryDto {
  rows: PageResult<LossReportRowDto>;
  /** sum of all losses of the filter (KM), not only of the page */
  totalLoss: number;
  totalQuantity: number;
  /** the month range actually used, "yyyy-MM-01" (the defaults filled in) */
  fromMonth: string;
  toMonth: string;
}
