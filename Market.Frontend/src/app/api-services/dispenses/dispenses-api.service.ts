import { inject, Injectable } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  CreateDispenseCommand,
  DispensableMedicationDto,
  GetDispenseByIdQueryDto,
  ListDispensesRequest,
  ListDispensesResponse,
  PreviewDispenseQueryDto,
  PreviewDispenseRequest,
} from './dispenses-api.model';

/**
 * Polica (#15): thin HTTP client for DispensesController (one method per endpoint, no state, no UI logic; see
 * api-services/readme.md).
 *
 * list/getById work for every role (administrator: whole chain; manager and pharmacist: own pharmacy).
 * searchMedications/preview/create need a manager or pharmacist (the administrator gets 403, which
 * errorLoggingInterceptor shows by itself). create answers 400 with field errors per line ("lines[1].quantity") and 409
 * when another user changed the same stock at the same moment.
 */
@Injectable({
  providedIn: 'root',
})
export class DispensesApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/dispenses`;
  private http = inject(HttpClient);

  /** GET /api/dispenses – one page of the history, newest first, with the filters of the request. */
  list(request: ListDispensesRequest): Observable<ListDispensesResponse> {
    return this.http.get<ListDispensesResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/dispenses/{id} – the dispense with the lots used; 404 / 403 for another pharmacy. */
  getById(id: number): Observable<GetDispenseByIdQueryDto> {
    return this.http.get<GetDispenseByIdQueryDto>(`${this.baseUrl}/${id}`);
  }

  /**
   * GET /api/dispenses/medications?q=...&limit=... – active medications with usable packs in the user's pharmacy, with
   * the available quantity (the dispense line autocomplete). q must not be empty (400).
   */
  searchMedications(q: string, limit = 10): Observable<DispensableMedicationDto[]> {
    const params = new HttpParams().set('q', q).set('limit', limit);
    return this.http.get<DispensableMedicationDto[]>(`${this.baseUrl}/medications`, { params });
  }

  /** POST /api/dispenses/preview – which lots FEFO would use; nothing is saved. */
  preview(payload: PreviewDispenseRequest): Observable<PreviewDispenseQueryDto> {
    return this.http.post<PreviewDispenseQueryDto>(`${this.baseUrl}/preview`, payload);
  }

  /** POST /api/dispenses → 201 { id }. Nothing is saved unless every line is covered. */
  create(payload: CreateDispenseCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }
}
