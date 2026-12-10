import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { GetChainDashboardQueryDto, GetPharmacyDashboardQueryDto } from './dashboard-api.model';

/**
 * Polica (#21): thin HTTP client for DashboardController. chain() is for the administrator, pharmacy() for a manager
 * (their own pharmacy); anyone else gets 403.
 */
@Injectable({
  providedIn: 'root',
})
export class DashboardApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/dashboard`;
  private http = inject(HttpClient);

  /** GET /api/dashboard/chain – cards, loss per month (12), table per pharmacy. */
  chain(): Observable<GetChainDashboardQueryDto> {
    return this.http.get<GetChainDashboardQueryDto>(`${this.baseUrl}/chain`);
  }

  /** GET /api/dashboard/pharmacy – cards, to-do counts, medications below their minimum. */
  pharmacy(): Observable<GetPharmacyDashboardQueryDto> {
    return this.http.get<GetPharmacyDashboardQueryDto>(`${this.baseUrl}/pharmacy`);
  }
}
