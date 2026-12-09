import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#14): types for /api/stock (StockController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/**
 * How close a batch is to its expiry date. Corresponds to: Market.Domain/Entities/Stock/ExpiryAlertLevel.cs.
 * Sent over JSON as a number (the API has no JsonStringEnumConverter), so the values must stay the same on both sides.
 * A batch further away than the first threshold has NO level (null in the DTO).
 */
export enum ExpiryAlertLevel {
  First = 1,
  Second = 2,
  Expired = 3,
}

/** Sort columns of the stock overview. Corresponds to: StockSortBy.cs (sent by name; the backend ignores letter case). */
export type StockSortBy = 'ExpiryDate' | 'Medication' | 'Quantity' | 'Value';

// === QUERIES (READ: every role, scoped to the own pharmacy in the handlers) ===

/**
 * Query parameters for GET /api/stock. Corresponds to: ListStockQuery.cs.
 * buildHttpParams() turns it into ?paging.page=1&paging.pageSize=10&search=parac&alertLevel=2&sortBy=ExpiryDate...
 * and leaves out every filter that is null (= no filter).
 */
export class ListStockRequest extends BasePagedQuery {
  /** medication name contains it, ATC code starts with it, or lot number starts with it */
  search?: string | null;
  /** "yyyy-MM-dd": only batches expiring on or before this day */
  expiryTo?: string | null;
  alertLevel?: ExpiryAlertLevel | null;
  /** false (default) hides stock items with 0 packs */
  includeZeroQuantity?: boolean;
  /** administrator only; the backend ignores it for a manager or pharmacist */
  pharmacyId?: number | null;
  sortBy?: StockSortBy;
  sortDescending?: boolean;
}

/** One row of the stock overview (one batch in one pharmacy). Corresponds to: ListStockQueryDto.cs */
export interface ListStockQueryDto {
  /** StockItem Id (used by the shelf location dialog) */
  id: number;
  pharmacyId: number;
  /** "AP-01 Centar" */
  pharmacyName: string;
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  lotNumber: string;
  /** "yyyy-MM-dd" (DateOnly) */
  expiryDate: string;
  /** packs on the shelf */
  quantity: number;
  /** weighted average purchase cost per pack, KM (4 decimals) */
  averageUnitCost: number;
  /** quantity × averageUnitCost, KM */
  value: number;
  shelfLocation: string | null;
  /** 0 = expires today, negative = already expired (computed by the backend from "today" in Sarajevo) */
  daysLeft: number;
  /** null = no warning; the badge colour follows this value, so it follows the Settings thresholds */
  alertLevel: ExpiryAlertLevel | null;
}

/** Paged response of GET /api/stock. */
export type ListStockResponse = PageResult<ListStockQueryDto>;

/** Query parameters for GET /api/stock/low-stock. Corresponds to: ListLowStockQuery.cs. */
export class ListLowStockRequest extends BasePagedQuery {
  /** medication name contains it, or ATC code starts with it */
  search?: string | null;
  /** administrator only */
  pharmacyId?: number | null;
}

/** One row of the low stock tab. Corresponds to: ListLowStockQueryDto.cs */
export interface ListLowStockQueryDto {
  pharmacyId: number;
  pharmacyName: string;
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  /** usable packs: not expired, not recalled */
  availableQuantity: number;
  minStockLevel: number;
  /** minStockLevel − availableQuantity (always > 0 in this list) */
  shortage: number;
}

/** Paged response of GET /api/stock/low-stock. */
export type ListLowStockResponse = PageResult<ListLowStockQueryDto>;

// === TRANSFER SUGGESTIONS (#17: manager of the source pharmacy or administrator) ===

/**
 * Response of GET /api/stock/{id}/transfer-suggestions. Corresponds to: GetTransferSuggestionsQueryDto.cs
 * The header fields describe the SOURCE batch; suggestions = the other active pharmacies that sold its medication in
 * the last lookbackDays days, highest consumption first, at most 5. Empty = no demand elsewhere.
 */
export interface GetTransferSuggestionsQueryDto {
  stockItemId: number;
  /** the source pharmacy (where the batch is now) */
  pharmacyId: number;
  /** "AP-01 Apoteka Centar" */
  pharmacyName: string;
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  /** days until expiry today: 0 = today, negative = expired (a transfer needs more than 0) */
  daysUntilExpiry: number;
  /** packs of this batch on the source shelf now (the default quantity to move) */
  quantity: number;
  /** TransferSuggestionLookbackDays from Settings, e.g. 30 */
  lookbackDays: number;
  suggestions: GetTransferSuggestionsQueryItemDto[];
}

/** One suggested destination. Corresponds to: GetTransferSuggestionsQueryItemDto (GetTransferSuggestionsQueryDto.cs) */
export interface GetTransferSuggestionsQueryItemDto {
  pharmacyId: number;
  /** "AP-03 Apoteka Ilidža" */
  pharmacyName: string;
  /** packs of this medication it dispensed in the last lookbackDays days */
  consumption: number;
  /** usable packs (not expired, not recalled) of this medication it holds now */
  currentStock: number;
  /** packs it is expected to sell before the batch expires: consumption / lookbackDays * daysUntilExpiry, rounded down */
  estimatedSellThrough: number;
}

// === COMMANDS (WRITE: manager or pharmacist of the pharmacy) ===

/** Body of PUT /api/stock/{id}/shelf-location. Corresponds to: UpdateShelfLocationCommand.cs */
export interface UpdateShelfLocationCommand {
  /** null clears the location */
  shelfLocation: string | null;
}
