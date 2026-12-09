import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';
import { ExpiryAlertLevel } from '../stock/stock-api.model';

/**
 * Polica (#16): types for /api/expiry-alerts (ExpiryAlertsController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 * The alert LEVEL enum is the one from the stock overview (#14, stock-api.model.ts): the same C# enum ExpiryAlertLevel.
 */

/**
 * What happened to the batch of an alert. Corresponds to: Market.Domain/Entities/Stock/ExpiryAlertResolution.cs.
 * Sent over JSON as a NUMBER, so the values must stay the same on both sides.
 */
export enum ExpiryAlertResolution {
  /** still on the shelf: the alert is open */
  None = 0,
  Transferred = 1,
  WrittenOff = 2,
  SoldOut = 3,
}

/**
 * Query parameters for GET /api/expiry-alerts. Corresponds to: ListExpiryAlertsQuery.cs.
 * buildHttpParams() leaves out every filter that is null (= no filter).
 */
export class ListExpiryAlertsRequest extends BasePagedQuery {
  level?: ExpiryAlertLevel | null;
  /** true = only acknowledged, false = only not yet acknowledged, null = both */
  acknowledged?: boolean | null;
  /** medication name contains it, ATC code or lot number starts with it */
  search?: string | null;
  /** false (default) hides alerts whose batch is already gone (sold out, transferred, written off) */
  includeResolved?: boolean;
  /** administrator only; ignored for a manager or pharmacist */
  pharmacyId?: number | null;
}

/** One row of the alert list. Corresponds to: ListExpiryAlertsQueryDto.cs */
export interface ListExpiryAlertsQueryDto {
  id: number;
  stockItemId: number;
  pharmacyId: number;
  /** "AP-01 Apoteka Centar" (shown to the administrator) */
  pharmacyName: string;
  medicationId: number;
  medicationName: string;
  medicationStrength: string;
  atcCode: string;
  lotNumber: string;
  /** calendar day "yyyy-MM-dd" */
  expiryDate: string;
  /** packs on the shelf now */
  quantity: number;
  shelfLocation: string | null;
  /** the level the alert was raised for */
  level: ExpiryAlertLevel;
  /** UTC timestamp */
  createdAt: string;
  /** UTC timestamp; null = not yet acknowledged */
  acknowledgedAt: string | null;
  acknowledgedByName: string | null;
  resolution: ExpiryAlertResolution;
  /** days until expiry today (0 = today, negative = expired) */
  daysLeft: number;
}

/** Paged response of GET /api/expiry-alerts. */
export type ListExpiryAlertsResponse = PageResult<ListExpiryAlertsQueryDto>;

/** Response of GET /api/expiry-alerts/unacknowledged-count. Corresponds to: UnacknowledgedAlertCountDto */
export interface UnacknowledgedAlertCountDto {
  count: number;
}

/** Response of POST /api/expiry-alerts/run (administrator). Corresponds to: RaiseExpiryAlertsResultDto */
export interface RaiseExpiryAlertsResultDto {
  checkedStockItems: number;
  createdAlerts: number;
  /** true = another run was saving at the same moment; the next run completes any rest */
  concurrentRunDetected: boolean;
}
