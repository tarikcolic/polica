import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#15): types for /api/dispenses (DispensesController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/**
 * How a medication was dispensed. Corresponds to: Market.Domain/Entities/Dispensing/DispenseType.cs.
 * Sent over JSON as a NUMBER (the API has no string enum converter), so the values must be the same numbers as in C#
 * (and as in the CHECK constraint "[Type] <> 1 OR [PrescriptionNumber] IS NOT NULL").
 */
export enum DispenseType {
  Prescription = 1,
  OverTheCounter = 2,
}

// === AUTOCOMPLETE (manager or pharmacist) ===

/**
 * One option of the dispense line autocomplete (GET /api/dispenses/medications?q=&limit=).
 * Corresponds to: DispensableMedicationDto.cs. Only medications with usable packs in the user's pharmacy come back.
 */
export interface DispensableMedicationDto {
  id: number;
  name: string;
  strength: string;
  atcCode: string;
  /** Rp. — may be dispensed only with type Prescription */
  isPrescriptionOnly: boolean;
  /** usable packs (not expired, not recalled) in the user's pharmacy, always > 0 */
  availableQuantity: number;
}

// === PREVIEW + CREATE (manager or pharmacist) ===

/** One requested line. Corresponds to: DispenseLineInput.cs (no batch: the FEFO allocator picks it). */
export interface DispenseLineInput {
  medicationId: number;
  /** packs */
  quantity: number;
}

/** Body of POST /api/dispenses/preview. Corresponds to: PreviewDispenseQuery.cs */
export interface PreviewDispenseRequest {
  lines: DispenseLineInput[];
}

/** One lot the allocator would use. Corresponds to: PreviewDispenseAllocationDto (in PreviewDispenseQueryDto.cs) */
export interface PreviewDispenseAllocationDto {
  stockItemId: number;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  /** e.g. "Regal B3"; null = not set */
  shelfLocation: string | null;
  quantity: number;
}

/** The preview of one requested line. Corresponds to: PreviewDispenseLineDto (in PreviewDispenseQueryDto.cs) */
export interface PreviewDispenseLineDto {
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  isPrescriptionOnly: boolean;
  requestedQuantity: number;
  /** usable packs right now (may have changed since the autocomplete showed them) */
  availableQuantity: number;
  /** false = not enough stock; allocations is then empty */
  isCovered: boolean;
  /** earliest expiry first */
  allocations: PreviewDispenseAllocationDto[];
}

/** Response of POST /api/dispenses/preview. Corresponds to: PreviewDispenseQueryDto.cs */
export interface PreviewDispenseQueryDto {
  allCovered: boolean;
  lines: PreviewDispenseLineDto[];
}

/**
 * Body of POST /api/dispenses → 201 { id }. Corresponds to: CreateDispenseCommand.cs.
 * No pharmacy, no number and no batch: the backend takes the user's own pharmacy, generates the number and allocates.
 */
export interface CreateDispenseCommand {
  type: DispenseType;
  /** required for Prescription; the backend ignores it over the counter */
  prescriptionNumber: string | null;
  lines: DispenseLineInput[];
}

// === HISTORY (every role, scoped in the handlers) ===

/**
 * Query parameters for GET /api/dispenses. Corresponds to: ListDispensesQuery.cs.
 * buildHttpParams() turns it into ?paging.page=1&paging.pageSize=10&type=1&dispensedFrom=2026-12-01 and leaves out every
 * filter that is null (= "all").
 */
export class ListDispensesRequest extends BasePagedQuery {
  type?: DispenseType | null;
  /** administrator only; the backend ignores it for a manager or pharmacist (always their own pharmacy) */
  pharmacyId?: number | null;
  /** "yyyy-MM-dd" (toDateOnly), inclusive, a Sarajevo day */
  dispensedFrom?: string | null;
  /** "yyyy-MM-dd", inclusive */
  dispensedTo?: string | null;
}

/** One row of the history. Corresponds to: ListDispensesQueryDto.cs */
export interface ListDispensesQueryDto {
  id: number;
  /** e.g. "DSP-2026-00017" */
  number: string;
  type: DispenseType;
  prescriptionNumber: string | null;
  /** UTC timestamp (ISO with "Z") */
  dispensedAt: string;
  /** "AP-01 Apoteka Centar" (shown to the administrator) */
  pharmacyName: string;
  pharmacistName: string;
  /** different medications */
  medicationCount: number;
  /** all packs */
  totalQuantity: number;
}

/** Paged response of GET /api/dispenses. */
export type ListDispensesResponse = PageResult<ListDispensesQueryDto>;

/** One row (one lot) of the detail. Corresponds to: GetDispenseByIdQueryItemDto (in GetDispenseByIdQueryDto.cs) */
export interface GetDispenseByIdQueryItemDto {
  id: number;
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  quantity: number;
  /** average purchase cost per pack at the moment of dispensing, KM (4 decimals) */
  unitCostSnapshot: number;
  /** quantity × unitCostSnapshot, KM */
  lineCost: number;
}

/** Response of GET /api/dispenses/{id}. Corresponds to: GetDispenseByIdQueryDto.cs */
export interface GetDispenseByIdQueryDto {
  id: number;
  number: string;
  type: DispenseType;
  prescriptionNumber: string | null;
  /** UTC timestamp */
  dispensedAt: string;
  pharmacyId: number;
  pharmacyName: string;
  pharmacistName: string;
  /** purchase value of all rows, KM */
  totalCost: number;
  items: GetDispenseByIdQueryItemDto[];
}
