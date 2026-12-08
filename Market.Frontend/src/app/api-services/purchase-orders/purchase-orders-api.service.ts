import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import { CreatedResponse } from '../../core/models/created-response';
import {
  GetPurchaseOrderByIdQueryDto,
  ListPurchaseOrdersRequest,
  ListPurchaseOrdersResponse,
  PurchaseOrderUpsertCommand,
  ReceiveGoodsCommand,
} from './purchase-orders-api.model';

/**
 * Polica (#12): thin HTTP client for PurchaseOrdersController (one method per endpoint, no state, no UI logic; see
 * api-services/readme.md).
 *
 * list/getById work for every role (administrator: whole chain; manager and, since #13, pharmacist: own pharmacy);
 * create/update/send/cancel need the manager of the order's pharmacy; receive (#13) a manager or pharmacist. Anyone else gets 403, and errorLoggingInterceptor shows that message by itself.
 * A forbidden status transition (e.g. editing a sent order) comes back as 409 with the reason in ErrorDto.message.
 */
@Injectable({
  providedIn: 'root',
})
export class PurchaseOrdersApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/purchase-orders`;
  private http = inject(HttpClient);

  /** GET /api/purchase-orders – one page, newest first, with the filters of the request. */
  list(request: ListPurchaseOrdersRequest): Observable<ListPurchaseOrdersResponse> {
    return this.http.get<ListPurchaseOrdersResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/purchase-orders/{id} – the order with its lines; 404 / 403 for another pharmacy. */
  getById(id: number): Observable<GetPurchaseOrderByIdQueryDto> {
    return this.http.get<GetPurchaseOrderByIdQueryDto>(`${this.baseUrl}/${id}`);
  }

  /** POST /api/purchase-orders → 201 { id }: a new DRAFT for the manager's own pharmacy. */
  create(payload: PurchaseOrderUpsertCommand): Observable<CreatedResponse> {
    return this.http.post<CreatedResponse>(this.baseUrl, payload);
  }

  /** PUT /api/purchase-orders/{id} → 204. Only a draft; a sent order → 409. */
  update(id: number, payload: PurchaseOrderUpsertCommand): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}`, payload);
  }

  /** POST /api/purchase-orders/{id}/send → 204 (no body): Draft → Sent. */
  send(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/send`, null);
  }

  /** POST /api/purchase-orders/{id}/cancel → 204 (no body): from Draft, or from Sent while nothing was received. */
  cancel(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/cancel`, null);
  }

  /**
   * Polica (#13): POST /api/purchase-orders/{id}/receipts → 204. A goods receipt (one delivery note, batch rows).
   * 400 with field errors such as "rows[1].expiryDate"; 409 when the order is not open or someone received it at the
   * same moment. Nothing is saved unless every row is accepted.
   */
  receive(id: number, payload: ReceiveGoodsCommand): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/receipts`, payload);
  }
}
