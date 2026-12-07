import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { AppSettingsDto } from './settings-api.model';

/**
 * Polica (#11): thin HTTP client for SettingsController (see api-services/readme.md).
 *
 * get() works for every logged-in role (later forms read a setting for their own validation, e.g. the goods receipt
 * in #13); update() needs the administrator (403 otherwise, shown by errorLoggingInterceptor).
 */
@Injectable({
  providedIn: 'root',
})
export class SettingsApiService {
  private readonly baseUrl = `${environment.apiUrl}/api/settings`;
  private http = inject(HttpClient);

  /** GET /api/settings – the current settings. */
  get(): Observable<AppSettingsDto> {
    return this.http.get<AppSettingsDto>(this.baseUrl);
  }

  /** PUT /api/settings → 204. Out-of-range values or second ≥ first → 400 with field errors. */
  update(payload: AppSettingsDto): Observable<void> {
    return this.http.put<void>(this.baseUrl, payload);
  }
}
