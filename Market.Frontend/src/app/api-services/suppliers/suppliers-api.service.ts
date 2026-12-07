import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  CheckTaxNumberAvailabilityQueryDto,
  CheckTaxNumberAvailabilityRequest,
  GetSupplierByIdQueryDto,
  ListSuppliersRequest,
  ListSuppliersResponse,
  SupplierLookupQueryDto,
  SupplierUpsertCommand,
} from './suppliers-api.model';

/**
 * Polica (#9): thin HTTP client for SuppliersController (one method per endpoint, no state, no UI logic;
 * see api-services/readme.md).
 *
 * list/getById/lookup work for the administrator and a manager; everything else needs the administrator. For anyone
 * else the backend answers 403 and errorLoggingInterceptor shows the message by itself. The access token is added by
 * authInterceptor.
 */
@Injectable({
  providedIn: 'root',
})
export class SuppliersApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/suppliers`;
  private http = inject(HttpClient);

  /** GET /api/suppliers – one page, sorted by name, with the optional filters of the request. */
  list(request: ListSuppliersRequest): Observable<ListSuppliersResponse> {
    return this.http.get<ListSuppliersResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/suppliers/lookup – ACTIVE suppliers as { id, name, taxNumber } for dropdowns (#12). */
  lookup(): Observable<SupplierLookupQueryDto[]> {
    return this.http.get<SupplierLookupQueryDto[]>(`${this.baseUrl}/lookup`);
  }

  /**
   * GET /api/suppliers/tax-number-available?value=...&excludeId=... – { available }.
   * Used by uniqueTaxNumberValidator (the async validator of the JIB field).
   */
  checkTaxNumberAvailable(request: CheckTaxNumberAvailabilityRequest): Observable<CheckTaxNumberAvailabilityQueryDto> {
    return this.http.get<CheckTaxNumberAvailabilityQueryDto>(`${this.baseUrl}/tax-number-available`, {
      // excludeId: null is left out of the URL by buildHttpParams
      params: buildHttpParams(request),
    });
  }

  /** GET /api/suppliers/{id} – 404 if it does not exist. */
  getById(id: number): Observable<GetSupplierByIdQueryDto> {
    return this.http.get<GetSupplierByIdQueryDto>(`${this.baseUrl}/${id}`);
  }

  /** POST /api/suppliers → 201 { id }. A duplicate JIB → 400 with a field error on "taxNumber". */
  create(payload: SupplierUpsertCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /** PUT /api/suppliers/{id} → 204. */
  update(id: number, payload: SupplierUpsertCommand): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, payload);
  }

  /** POST /api/suppliers/{id}/activate → 204 (no body). */
  activate(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/activate`, null);
  }

  /** POST /api/suppliers/{id}/deactivate → 204 (no body). From #12 on: 409 while it has an open purchase order. */
  deactivate(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/deactivate`, null);
  }
}
