import { ParamMap, Params } from '@angular/router';
import { MedicationSortBy } from '../../../api-services/medications/medications-api.model';

/**
 * Polica (#10): the catalog search state as it lives in the page URL, e.g.
 *   /admin/medications?q=N02&dosageFormId=1&prescriptionOnly=true&sort=atc&dir=desc&page=2&pageSize=20
 *
 * The URL is the single source of truth for the catalog page: refreshing the page, a bookmark, a link sent to a
 * colleague and the browser's Back button all give the same filters, sorting and page. These two pure functions are
 * the only place that knows the parameter names and their defaults:
 *   readMedicationUrlState()  URL → state   (bad or missing values fall back to the defaults)
 *   toQueryParams()            state change → URL parameters (a default value becomes null = removed from the URL,
 *                              so a page with no filters has a clean address)
 */
export interface MedicationUrlState {
  /** search text: name contains it, or ATC code starts with it */
  q: string;
  dosageFormId: number | null;
  manufacturerId: number | null;
  /** true = prescription only, false = OTC only, null = all */
  prescriptionOnly: boolean | null;
  /** true = active, false = inactive, null = all */
  isActive: boolean | null;
  sortBy: MedicationSortBy;
  sortDescending: boolean;
  page: number;
  pageSize: number;
}

/** The page sizes the shared paginator bar offers (fit-paginator-bar); any other value in the URL is ignored. */
export const PAGE_SIZES = [5, 10, 20, 50] as const;
export const DEFAULT_PAGE_SIZE = 10;

/** Parses the URL into a complete state. Never throws: a hand-edited URL with nonsense just gets the defaults. */
export function readMedicationUrlState(params: ParamMap): MedicationUrlState {
  const pageSize = toPositiveInt(params.get('pageSize'));

  return {
    q: (params.get('q') ?? '').trim(),
    dosageFormId: toPositiveInt(params.get('dosageFormId')),
    manufacturerId: toPositiveInt(params.get('manufacturerId')),
    prescriptionOnly: toBool(params.get('prescriptionOnly')),
    isActive: toBool(params.get('active')),
    sortBy: params.get('sort') === 'atc' ? 'AtcCode' : 'Name',
    sortDescending: params.get('dir') === 'desc',
    page: toPositiveInt(params.get('page')) ?? 1,
    pageSize: pageSize && (PAGE_SIZES as readonly number[]).includes(pageSize) ? pageSize : DEFAULT_PAGE_SIZE,
  };
}

/**
 * Turns a partial state change into router query params. Used with queryParamsHandling: 'merge', where a null value
 * REMOVES the parameter. Only the keys present in `change` are touched.
 */
export function toQueryParams(change: Partial<MedicationUrlState>): Params {
  const params: Params = {};

  if ('q' in change) params['q'] = change.q || null;
  if ('dosageFormId' in change) params['dosageFormId'] = change.dosageFormId ?? null;
  if ('manufacturerId' in change) params['manufacturerId'] = change.manufacturerId ?? null;
  if ('prescriptionOnly' in change) params['prescriptionOnly'] = change.prescriptionOnly ?? null;
  if ('isActive' in change) params['active'] = change.isActive ?? null;
  if ('sortBy' in change) params['sort'] = change.sortBy === 'AtcCode' ? 'atc' : null;
  if ('sortDescending' in change) params['dir'] = change.sortDescending ? 'desc' : null;
  if ('page' in change) params['page'] = change.page && change.page > 1 ? change.page : null;
  if ('pageSize' in change) {
    params['pageSize'] = change.pageSize && change.pageSize !== DEFAULT_PAGE_SIZE ? change.pageSize : null;
  }

  return params;
}

/** "3" → 3; anything that is not a whole number above 0 ("", "abc", "-1", "2.5") → null. */
function toPositiveInt(value: string | null): number | null {
  const n = Number(value);
  return value && Number.isInteger(n) && n > 0 ? n : null;
}

/** "true" → true, "false" → false, anything else → null (no filter). */
function toBool(value: string | null): boolean | null {
  return value === 'true' ? true : value === 'false' ? false : null;
}
