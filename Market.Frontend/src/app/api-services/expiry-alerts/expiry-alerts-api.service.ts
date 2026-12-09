import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import {
  ListExpiryAlertsRequest,
  ListExpiryAlertsResponse,
  RaiseExpiryAlertsResultDto,
  UnacknowledgedAlertCountDto,
} from './expiry-alerts-api.model';

/**
 * Polica (#16): thin HTTP client for ExpiryAlertsController (one method per endpoint, no state, no UI logic; see
 * api-services/readme.md).
 *
 * list/unacknowledgedCount work for every logged-in role (staff: own pharmacy; administrator: whole chain).
 * acknowledge needs a manager or pharmacist of the alert's pharmacy; run needs the administrator (403 otherwise, which
 * errorLoggingInterceptor shows by itself).
 */
@Injectable({
  providedIn: 'root',
})
export class ExpiryAlertsApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/expiry-alerts`;
  private http = inject(HttpClient);

  /** GET /api/expiry-alerts – one page, earliest expiry first. */
  list(request: ListExpiryAlertsRequest): Observable<ListExpiryAlertsResponse> {
    return this.http.get<ListExpiryAlertsResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/expiry-alerts/unacknowledged-count – the number on the header bell. */
  unacknowledgedCount(): Observable<UnacknowledgedAlertCountDto> {
    return this.http.get<UnacknowledgedAlertCountDto>(`${this.baseUrl}/unacknowledged-count`);
  }

  /** POST /api/expiry-alerts/{id}/acknowledge → 204 (no body). 409 when someone acknowledged it first. */
  acknowledge(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/acknowledge`, null);
  }

  /** POST /api/expiry-alerts/run → what the run did (administrator; safe to repeat). */
  run(): Observable<RaiseExpiryAlertsResultDto> {
    return this.http.post<RaiseExpiryAlertsResultDto>(`${this.baseUrl}/run`, null);
  }
}
