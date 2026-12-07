import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#10): types for /api/medications (MedicationsController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/** Sort columns of the catalog. Corresponds to: MedicationSortBy.cs (sent by name; the backend ignores letter case). */
export type MedicationSortBy = 'Name' | 'AtcCode';

// === QUERIES (READ: every role) ===

/**
 * Query parameters for GET /api/medications. Corresponds to: ListMedicationsQuery.cs.
 * buildHttpParams() turns it into ?paging.page=1&paging.pageSize=10&search=N02&prescriptionOnly=true&sortBy=AtcCode...
 * and leaves out every filter that is null (= "all").
 *
 * The medication catalog page does NOT keep its state here between visits: the page's URL is the source of truth
 * (?q=...&page=2), and this object is rebuilt from the URL on every change (see MedicationsComponent).
 */
export class ListMedicationsRequest extends BasePagedQuery {
  /** name contains it, or ATC code starts with it */
  search?: string | null;
  dosageFormId?: number | null;
  manufacturerId?: number | null;
  /** true = prescription only, false = OTC only, null = all */
  prescriptionOnly?: boolean | null;
  /** true = only active, false = only inactive, null = all */
  isActive?: boolean | null;
  sortBy?: MedicationSortBy;
  sortDescending?: boolean;
}

/** One row of the catalog. Corresponds to: ListMedicationsQueryDto.cs */
export interface ListMedicationsQueryDto {
  id: number;
  name: string;
  /** e.g. "N02BE01", always uppercase */
  atcCode: string;
  strength: string;
  packSize: number;
  isPrescriptionOnly: boolean;
  minStockLevel: number;
  manufacturerName: string;
  dosageFormName: string;
  isActive: boolean;
}

/** Paged response of GET /api/medications. */
export type ListMedicationsResponse = PageResult<ListMedicationsQueryDto>;

/** Response of GET /api/medications/{id}. Corresponds to: GetMedicationByIdQueryDto.cs */
export interface GetMedicationByIdQueryDto {
  id: number;
  name: string;
  atcCode: string;
  strength: string;
  packSize: number;
  isPrescriptionOnly: boolean;
  minStockLevel: number;
  manufacturerId: number;
  manufacturerName: string;
  dosageFormId: number;
  dosageFormName: string;
  isActive: boolean;
}

/**
 * One option of the autocomplete, GET /api/medications/search?q=...&limit=... (ACTIVE medications only).
 * Corresponds to: MedicationSearchResultDto.cs. First used by the purchase order lines in #12.
 */
export interface MedicationSearchResultDto {
  id: number;
  name: string;
  strength: string;
  atcCode: string;
}

// === COMMANDS (WRITE, administrator only) ===

/**
 * Body of POST /api/medications and PUT /api/medications/{id} (CreateMedicationCommand.cs and
 * UpdateMedicationCommand.cs have the same fields; the Id of PUT travels in the URL). No isActive:
 * activate()/deactivate() change it.
 */
export interface MedicationUpsertCommand {
  name: string;
  /** any letter case; the backend stores it in uppercase */
  atcCode: string;
  strength: string;
  packSize: number;
  isPrescriptionOnly: boolean;
  minStockLevel: number;
  manufacturerId: number;
  dosageFormId: number;
}
