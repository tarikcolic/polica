import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  GetLossReportQueryDto,
  GetWriteOffSourceQueryDto,
  ListWriteOffsRequest,
  ListWriteOffsResponse,
  LossReportRequest,
  ProposeWriteOffCommand,
  RejectWriteOffCommand,
} from './write-offs-api.model';

/**
 * Polica (#20): thin HTTP client for WriteOffsController (one method per endpoint, no state, no UI logic; see
 * api-services/readme.md).
 *
 * list works for every role (own pharmacy for staff, whole chain for the administrator); source/propose need a
 * pharmacist or manager of the batch's pharmacy; approve/reject the manager of that pharmacy (a pharmacist gets 403);
 * losses the administrator or a manager. A forbidden transition (e.g. approving twice) comes back as 409 with the
 * reason in ErrorDto.message.
 */
@Injectable({
  providedIn: 'root',
})
export class WriteOffsApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/write-offs`;
  private http = inject(HttpClient);

  /** GET /api/write-offs – one page, newest proposal first, with the filters of the request. */
  list(request: ListWriteOffsRequest): Observable<ListWriteOffsResponse> {
    return this.http.get<ListWriteOffsResponse>(this.baseUrl, { params: buildHttpParams(request) });
  }

  /** GET /api/write-offs/source/{stockItemId} – the batch for the propose dialog, with its available quantity. */
  source(stockItemId: number): Observable<GetWriteOffSourceQueryDto> {
    return this.http.get<GetWriteOffSourceQueryDto>(`${this.baseUrl}/source/${stockItemId}`);
  }

  /** POST /api/write-offs → 201 { id }: a new proposal in status Pending. 400 with field errors. */
  propose(payload: ProposeWriteOffCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /** POST /api/write-offs/{id}/approve → 204: Pending → Approved; the packs leave the shelf. Manager only. */
  approve(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/approve`, null);
  }

  /** POST /api/write-offs/{id}/reject → 204: Pending → Rejected, with the required note. Manager only. */
  reject(id: number, payload: RejectWriteOffCommand): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/reject`, payload);
  }

  /** GET /api/write-offs/losses – the loss report: a page of approved write-offs and the total loss of the filter. */
  losses(request: LossReportRequest): Observable<GetLossReportQueryDto> {
    return this.http.get<GetLossReportQueryDto>(`${this.baseUrl}/losses`, { params: buildHttpParams(request) });
  }
}
