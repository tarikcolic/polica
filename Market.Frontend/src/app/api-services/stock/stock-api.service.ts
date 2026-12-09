import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { buildHttpParams } from '../../core/models/build-http-params';
import {
  GetTransferSuggestionsQueryDto,
  ListLowStockRequest,
  ListLowStockResponse,
  ListStockRequest,
  ListStockResponse,
  UpdateShelfLocationCommand,
} from './stock-api.model';

/**
 * Polica (#14): thin HTTP client for StockController (one method per endpoint, no state, no UI logic;
 * see api-services/readme.md).
 *
 * Both lists work for every logged-in role: the backend returns only the user's own pharmacy to a manager or
 * pharmacist, and the whole chain (or the chosen pharmacy) to the administrator. updateShelfLocation needs a manager
 * or pharmacist of the stock item's pharmacy (403 otherwise; errorLoggingInterceptor shows that message by itself).
 */
@Injectable({
  providedIn: 'root',
})
export class StockApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/stock`;
  private http = inject(HttpClient);

  /** GET /api/stock – one page of batches with days left and alert level. */
  list(request: ListStockRequest): Observable<ListStockResponse> {
    return this.http.get<ListStockResponse>(this.baseUrl, {
      params: buildHttpParams(request),
    });
  }

  /** GET /api/stock/low-stock – medications below their minimum, biggest shortage first. */
  lowStock(request: ListLowStockRequest): Observable<ListLowStockResponse> {
    return this.http.get<ListLowStockResponse>(`${this.baseUrl}/low-stock`, {
      params: buildHttpParams(request),
    });
  }

  /**
   * Polica (#17): GET /api/stock/{id}/transfer-suggestions – where this batch could go (top 5 pharmacies by
   * consumption). Manager of the batch's pharmacy or administrator; 403 for anyone else.
   */
  transferSuggestions(stockItemId: number): Observable<GetTransferSuggestionsQueryDto> {
    return this.http.get<GetTransferSuggestionsQueryDto>(`${this.baseUrl}/${stockItemId}/transfer-suggestions`);
  }

  /** PUT /api/stock/{id}/shelf-location → 204. Too long → 400 with a field error on "shelfLocation". */
  updateShelfLocation(id: number, payload: UpdateShelfLocationCommand): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/${id}/shelf-location`, payload);
  }
}
