import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  GetTransferSourceQueryDto,
  ListStockTransfersRequest,
  ListStockTransfersResponse,
  RejectStockTransferCommand,
  RequestStockTransferCommand,
} from './transfers-api.model';

/**
 * Polica (#18, #19): thin HTTP client for TransfersController (one method per endpoint, no state, no UI logic; see
 * api-services/readme.md).
 *
 * list works for every role (administrator: whole chain; manager and pharmacist: transfers from or to their pharmacy);
 * source/request/cancel need the manager of the SOURCE pharmacy, approve/reject the manager of the DESTINATION;
 * ship needs a manager or pharmacist of the SOURCE, receive one of the DESTINATION (#19). Anyone else gets 403, which errorLoggingInterceptor shows by itself. A forbidden status transition (e.g. approving twice)
 * comes back as 409 with the reason in ErrorDto.message.
 */
@Injectable({
  providedIn: 'root',
})
export class TransfersApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/transfers`;
  private http = inject(HttpClient);

  /** GET /api/transfers – one page, newest request first, with the filters of the request. */
  list(request: ListStockTransfersRequest): Observable<ListStockTransfersResponse> {
    return this.http.get<ListStockTransfersResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/transfers/source/{stockItemId} – the batch to move and its available quantity (stepper step 1). */
  source(stockItemId: number): Observable<GetTransferSourceQueryDto> {
    return this.http.get<GetTransferSourceQueryDto>(`${this.baseUrl}/source/${stockItemId}`);
  }

  /** POST /api/transfers → 201 { id }: a new transfer in status Requested. 400 with field errors per step. */
  request(payload: RequestStockTransferCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /** POST /api/transfers/{id}/approve → 204 (no body): Requested → Approved. Destination manager only. */
  approve(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/approve`, null);
  }

  /** POST /api/transfers/{id}/reject → 204: Requested → Rejected, with the required note. Destination manager only. */
  reject(id: number, payload: RejectStockTransferCommand): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/reject`, payload);
  }

  /** POST /api/transfers/{id}/cancel → 204 (no body): Requested / Approved → Cancelled. Source manager only. */
  cancel(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/cancel`, null);
  }

  /**
   * POST /api/transfers/{id}/ship → 204 (no body): Approved → Shipped; the packs leave the source stock at once.
   * Manager or pharmacist of the SOURCE. 409 when the shelf no longer has the packs (dispensed after the approval).
   */
  ship(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/ship`, null);
  }

  /**
   * POST /api/transfers/{id}/receive → 204 (no body): Shipped → Received; the packs are added to the destination's
   * stock of the same batch at the source's cost. Manager or pharmacist of the DESTINATION.
   */
  receive(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/receive`, null);
  }
}
