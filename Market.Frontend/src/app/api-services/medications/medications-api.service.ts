import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  GetMedicationByIdQueryDto,
  ListMedicationsRequest,
  ListMedicationsResponse,
  MedicationSearchResultDto,
  MedicationUpsertCommand,
} from './medications-api.model';

/**
 * Polica (#10): thin HTTP client for MedicationsController (one method per endpoint, no state, no UI logic;
 * see api-services/readme.md).
 *
 * list/search/getById work for every logged-in role; create/update/activate/deactivate need the administrator
 * (anyone else gets 403, and errorLoggingInterceptor shows the message by itself). The access token is added by
 * authInterceptor.
 */
@Injectable({
  providedIn: 'root',
})
export class MedicationsApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/medications`;
  private http = inject(HttpClient);

  /** GET /api/medications – one page of the catalog with the filters and sorting of the request. */
  list(request: ListMedicationsRequest): Observable<ListMedicationsResponse> {
    return this.http.get<ListMedicationsResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /**
   * GET /api/medications/search?q=...&limit=... – ACTIVE medications for an autocomplete (#12, #15).
   * q must not be empty (400).
   */
  search(q: string, limit = 10): Observable<MedicationSearchResultDto[]> {
    const params = new HttpParams().set('q', q).set('limit', limit);
    return this.http.get<MedicationSearchResultDto[]>(`${this.baseUrl}/search`, { params });
  }

  /** GET /api/medications/{id} – 404 if it does not exist. */
  getById(id: number): Observable<GetMedicationByIdQueryDto> {
    return this.http.get<GetMedicationByIdQueryDto>(`${this.baseUrl}/${id}`);
  }

  /** POST /api/medications → 201 { id }. Invalid ATC / duplicate → 400 with a field error. */
  create(payload: MedicationUpsertCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /** PUT /api/medications/{id} → 204. */
  update(id: number, payload: MedicationUpsertCommand): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, payload);
  }

  /** POST /api/medications/{id}/activate → 204 (no body). */
  activate(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/activate`, null);
  }

  /** POST /api/medications/{id}/deactivate → 204 (no body); the medication leaves the autocomplete. */
  deactivate(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/deactivate`, null);
  }
}
