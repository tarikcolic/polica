import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  CreateEmployeeCommand,
  GetEmployeeByIdQueryDto,
  ListEmployeesRequest,
  ListEmployeesResponse,
  UpdateEmployeeCommand,
} from './employees-api.model';

/**
 * Polica (#8): thin HTTP client for EmployeesController (one method per endpoint, no state, no UI logic;
 * see api-services/readme.md).
 *
 * Every endpoint needs the administrator: for anyone else the backend answers 403 and errorLoggingInterceptor shows
 * "Nemate dozvolu za ovu akciju." by itself. The access token is added by authInterceptor.
 */
@Injectable({
  providedIn: 'root',
})
export class EmployeesApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/employees`;
  private http = inject(HttpClient);

  /** GET /api/employees – one page, sorted by last and first name, with the optional filters of the request. */
  list(request: ListEmployeesRequest): Observable<ListEmployeesResponse> {
    return this.http.get<ListEmployeesResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/employees/{id} – 404 if it does not exist. */
  getById(id: number): Observable<GetEmployeeByIdQueryDto> {
    return this.http.get<GetEmployeeByIdQueryDto>(`${this.baseUrl}/${id}`);
  }

  /** POST /api/employees → 201 { id }. Rule violations → 400 with a field error (email, pharmacyId, ...). */
  create(payload: CreateEmployeeCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /** PUT /api/employees/{id} → 204. */
  update(id: number, payload: UpdateEmployeeCommand): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, payload);
  }

  /** POST /api/employees/{id}/activate → 204 (no body); 409 if the pharmacy already has an active manager. */
  activate(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/activate`, null);
  }

  /** POST /api/employees/{id}/deactivate → 204 (no body); 409 for your own account. */
  deactivate(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/deactivate`, null);
  }
}
