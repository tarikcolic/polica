import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#9): types for /api/suppliers (SuppliersController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

// === QUERIES (READ: administrator or manager) ===

/**
 * Query parameters for GET /api/suppliers. Corresponds to: ListSuppliersQuery.cs.
 * buildHttpParams() turns it into ?paging.page=1&paging.pageSize=10&search=medica&cityId=1&isActive=true
 * and leaves out every filter that is null (= "all").
 */
export class ListSuppliersRequest extends BasePagedQuery {
  /** part of the name or of the JIB */
  search?: string | null;
  cityId?: number | null;
  /** true = only active, false = only inactive, null = all */
  isActive?: boolean | null;
}

/** One row of the list. Corresponds to: ListSuppliersQueryDto.cs */
export interface ListSuppliersQueryDto {
  id: number;
  name: string;
  /** JIB, 13 digits */
  taxNumber: string;
  email: string;
  phone: string;
  cityName: string;
  isActive: boolean;
}

/** Paged response of GET /api/suppliers. */
export type ListSuppliersResponse = PageResult<ListSuppliersQueryDto>;

/** Response of GET /api/suppliers/{id}. Corresponds to: GetSupplierByIdQueryDto.cs */
export interface GetSupplierByIdQueryDto {
  id: number;
  name: string;
  taxNumber: string;
  email: string;
  phone: string;
  address: string;
  cityId: number;
  cityName: string;
  isActive: boolean;
}

/**
 * One option of GET /api/suppliers/lookup: ACTIVE suppliers only. Corresponds to: SupplierLookupQueryDto.cs.
 * First used by the purchase order form in #12.
 */
export interface SupplierLookupQueryDto {
  id: number;
  name: string;
  taxNumber: string;
}

/**
 * Query parameters of GET /api/suppliers/tax-number-available (administrator).
 * Corresponds to: CheckTaxNumberAvailabilityQuery.cs.
 */
export interface CheckTaxNumberAvailabilityRequest {
  /** the JIB to check, 13 digits */
  value: string;
  /** edit mode: the supplier being edited (not a duplicate of itself); null on the create page */
  excludeId: number | null;
}

/** Response of the availability check. Corresponds to: CheckTaxNumberAvailabilityQueryDto.cs */
export interface CheckTaxNumberAvailabilityQueryDto {
  available: boolean;
}

// === COMMANDS (WRITE, administrator only) ===

/**
 * Body of POST /api/suppliers and PUT /api/suppliers/{id} (CreateSupplierCommand.cs and UpdateSupplierCommand.cs have
 * the same fields; the Id of PUT travels in the URL). No isActive: activate()/deactivate() change it.
 */
export interface SupplierUpsertCommand {
  name: string;
  taxNumber: string;
  email: string;
  phone: string;
  address: string;
  cityId: number;
}
