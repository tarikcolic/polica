import { inject, Injectable, signal } from '@angular/core';
import { ExpiryAlertsApiService } from '../../api-services/expiry-alerts/expiry-alerts-api.service';

/**
 * Polica (#16): the number on the bell in the sidebar header: alerts of the user's pharmacy (administrator: the whole
 * chain) that nobody has acknowledged and whose batch is still on the shelf (issue #16: "unacknowledged count as a badge
 * in the header").
 *
 * One instance for the whole app (providedIn: 'root'), holding the count in a SIGNAL: the layout's template reads
 * count() and Angular updates the badge whenever refresh() sets a new value.
 * Who calls refresh():
 *   - AdminLayoutComponent, after every navigation (NavigationEnd), so the number is fresh whenever the user moves on;
 *   - the alert list, right after an acknowledge or a job run, so the badge changes at once.
 * The backend counts with the same filters as the list's default view (ExpiryAlertFilters), so badge and list agree.
 */
@Injectable({ providedIn: 'root' })
export class ExpiryAlertBadgeService {
  private readonly api = inject(ExpiryAlertsApiService);

  private readonly countSignal = signal(0);

  /** Read-only view of the count for templates and components. */
  readonly count = this.countSignal.asReadonly();

  /** GET /api/expiry-alerts/unacknowledged-count and store the result. */
  refresh(): void {
    this.api.unacknowledgedCount().subscribe({
      next: (result) => this.countSignal.set(result.count),
      // a failed background refresh keeps the last number; the next navigation tries again
      error: () => {},
    });
  }
}
