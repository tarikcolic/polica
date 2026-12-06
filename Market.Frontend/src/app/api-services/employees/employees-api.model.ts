import { BasePagedQuery } from '../../core/models/paging/base-paged-query';
import { PageResult } from '../../core/models/paging/page-result';

/**
 * Polica (#8): types for /api/employees (EmployeesController.cs).
 * Each type mirrors one backend class; the comment names it, so a change on one side is easy to find on the other.
 */

/**
 * The ONE role of an employee. Corresponds to: Market.Domain/Entities/Identity/UserRole.cs.
 * The API sends it as a NUMBER (it has no string enum converter), so the values must stay equal to the backend's.
 * The backend stores it in the starter's three flags (isAdmin / isManager / isEmployee); "Pharmacist" is the
 * starter's "employee" flag.
 */
export enum UserRole {
  Administrator = 1,
  Manager = 2,
  Pharmacist = 3,
}

/** All roles in display order, for the role dropdowns (filter and form). */
export const USER_ROLES: readonly UserRole[] = [UserRole.Administrator, UserRole.Manager, UserRole.Pharmacist];

/**
 * Translation key of a role. The keys already exist for the sidebar's role chip (ADMIN_PANEL.ROLES.*), so the
 * employee screen uses the same words for the same roles.
 */
export function roleTranslationKey(role: UserRole): string {
  switch (role) {
    case UserRole.Administrator:
      return 'ADMIN_PANEL.ROLES.ADMIN';
    case UserRole.Manager:
      return 'ADMIN_PANEL.ROLES.MANAGER';
    default:
      return 'ADMIN_PANEL.ROLES.EMPLOYEE';
  }
}

/** true for the roles that belong to a pharmacy (the pharmacy field is shown and required only for them). */
export function roleNeedsPharmacy(role: UserRole | null | undefined): boolean {
  return role === UserRole.Manager || role === UserRole.Pharmacist;
}

// === QUERIES (READ) ===

/**
 * Query parameters for GET /api/employees. Corresponds to: ListEmployeesQuery.cs.
 * buildHttpParams() turns it into ?paging.page=1&paging.pageSize=10&search=amra&role=2&pharmacyId=1&isActive=true
 * and leaves out every filter that is null (= "all").
 */
export class ListEmployeesRequest extends BasePagedQuery {
  /** part of the first name, last name or email */
  search?: string | null;
  role?: UserRole | null;
  pharmacyId?: number | null;
  /** true = only active, false = only inactive, null = all */
  isActive?: boolean | null;
}

/** One row of the list. Corresponds to: ListEmployeesQueryDto.cs */
export interface ListEmployeesQueryDto {
  id: number;
  firstname: string;
  lastname: string;
  email: string;
  role: UserRole;
  /** null for an administrator */
  pharmacyId?: number | null;
  pharmacyCode?: string | null;
  pharmacyName?: string | null;
  isActive: boolean;
}

/** Paged response of GET /api/employees. */
export type ListEmployeesResponse = PageResult<ListEmployeesQueryDto>;

/** Response of GET /api/employees/{id}. Corresponds to: GetEmployeeByIdQueryDto.cs */
export interface GetEmployeeByIdQueryDto {
  id: number;
  firstname: string;
  lastname: string;
  email: string;
  role: UserRole;
  pharmacyId?: number | null;
  /** code, name and state of the employee's pharmacy (the form needs them when that pharmacy is inactive) */
  pharmacyCode?: string | null;
  pharmacyName?: string | null;
  pharmacyIsActive?: boolean | null;
  isActive: boolean;
}

// === COMMANDS (WRITE, administrator only) ===

/**
 * Body of PUT /api/employees/{id}. Corresponds to: UpdateEmployeeCommand.cs.
 * No password and no isActive (see the backend command's remarks); the Id travels in the URL only.
 */
export interface UpdateEmployeeCommand {
  firstname: string;
  lastname: string;
  email: string;
  role: UserRole;
  /** must be null for an administrator, required for a manager and a pharmacist */
  pharmacyId: number | null;
}

/** Body of POST /api/employees. Corresponds to: CreateEmployeeCommand.cs: the update fields + the initial password. */
export interface CreateEmployeeCommand extends UpdateEmployeeCommand {
  password: string;
}
