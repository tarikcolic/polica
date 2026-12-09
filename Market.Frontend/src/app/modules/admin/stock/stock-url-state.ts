import { ParamMap, Params } from '@angular/router';
import { ExpiryAlertLevel, StockSortBy } from '../../../api-services/stock/stock-api.model';
import { DEFAULT_PAGE_SIZE, PAGE_SIZES } from '../medications/medication-url-state';

/**
 * Polica (#14): the state of the batch list ("Serije" tab) as it lives in the page URL, e.g.
 *   /admin/stock?q=parac&expiryTo=2027-03-31&level=second&zero=true&pharmacyId=2&sort=value&dir=desc&page=2
 *
 * The same pattern as the medication catalog (#10, medication-url-state.ts): the URL is the single source of truth, so
 * a refresh, a bookmark or the Back button show the same filters, sorting and page. These two pure functions are the
 * only place that knows the parameter names and their defaults:
 *   readStockUrlState()  URL → state   (bad or missing values fall back to the defaults)
 *   toStockQueryParams() state change → URL parameters (a default value becomes null = removed from the URL)
 * The page sizes are the same as in the catalog (the shared paginator bar offers them).
 */
export interface StockUrlState {
  /** search text: medication name, ATC prefix or lot prefix */
  q: string;
  /** "yyyy-MM-dd" or null = no limit */
  expiryTo: string | null;
  alertLevel: ExpiryAlertLevel | null;
  includeZeroQuantity: boolean;
  /** administrator only (the backend ignores it for other roles) */
  pharmacyId: number | null;
  sortBy: StockSortBy;
  sortDescending: boolean;
  page: number;
  pageSize: number;
}

/** URL word ↔ enum value of the alert level, so the address reads ?level=second instead of ?level=2. */
const LEVEL_PARAMS: Record<string, ExpiryAlertLevel> = {
  first: ExpiryAlertLevel.First,
  second: ExpiryAlertLevel.Second,
  expired: ExpiryAlertLevel.Expired,
};

/** URL word ↔ sort column; the default (ExpiryDate) has no word and is simply absent from the URL. */
const SORT_PARAMS: Record<string, StockSortBy> = {
  medication: 'Medication',
  quantity: 'Quantity',
  value: 'Value',
};

/** Parses the URL into a complete state. Never throws: a hand-edited URL with nonsense just gets the defaults. */
export function readStockUrlState(params: ParamMap): StockUrlState {
  const pageSize = toPositiveInt(params.get('pageSize'));
  const expiryTo = params.get('expiryTo');

  return {
    q: (params.get('q') ?? '').trim(),
    // only a real "yyyy-MM-dd" is passed on (anything else would be a 400 from the API)
    expiryTo: expiryTo && /^\d{4}-\d{2}-\d{2}$/.test(expiryTo) ? expiryTo : null,
    alertLevel: LEVEL_PARAMS[params.get('level') ?? ''] ?? null,
    includeZeroQuantity: params.get('zero') === 'true',
    pharmacyId: toPositiveInt(params.get('pharmacyId')),
    sortBy: SORT_PARAMS[params.get('sort') ?? ''] ?? 'ExpiryDate',
    sortDescending: params.get('dir') === 'desc',
    page: toPositiveInt(params.get('page')) ?? 1,
    pageSize: pageSize && (PAGE_SIZES as readonly number[]).includes(pageSize) ? pageSize : DEFAULT_PAGE_SIZE,
  };
}

/**
 * Turns a partial state change into router query params. Used with queryParamsHandling: 'merge', where a null value
 * REMOVES the parameter. Only the keys present in `change` are touched.
 */
export function toStockQueryParams(change: Partial<StockUrlState>): Params {
  const params: Params = {};

  if ('q' in change) params['q'] = change.q || null;
  if ('expiryTo' in change) params['expiryTo'] = change.expiryTo ?? null;
  if ('alertLevel' in change) params['level'] = keyOf(LEVEL_PARAMS, change.alertLevel);
  if ('includeZeroQuantity' in change) params['zero'] = change.includeZeroQuantity ? 'true' : null;
  if ('pharmacyId' in change) params['pharmacyId'] = change.pharmacyId ?? null;
  if ('sortBy' in change) params['sort'] = keyOf(SORT_PARAMS, change.sortBy);
  if ('sortDescending' in change) params['dir'] = change.sortDescending ? 'desc' : null;
  if ('page' in change) params['page'] = change.page && change.page > 1 ? change.page : null;
  if ('pageSize' in change) {
    params['pageSize'] = change.pageSize && change.pageSize !== DEFAULT_PAGE_SIZE ? change.pageSize : null;
  }

  return params;
}

/** The URL word of a value (e.g. Second → "second"), or null when it has none (null, or the default sort). */
function keyOf<T>(map: Record<string, T>, value: T | null | undefined): string | null {
  return Object.keys(map).find((key) => map[key] === value) ?? null;
}

/** "3" → 3; anything that is not a whole number above 0 ("", "abc", "-1", "2.5") → null. */
function toPositiveInt(value: string | null): number | null {
  const n = Number(value);
  return value && Number.isInteger(n) && n > 0 ? n : null;
}
