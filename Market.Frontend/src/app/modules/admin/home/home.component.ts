import { Component, inject } from '@angular/core';
import { CurrentUserService } from '../../../core/services/auth/current-user.service';

/**
 * Polica (#4): start page of the staff area (route /admin), shown to all three roles
 * (chain administrator, pharmacy manager, pharmacist).
 *
 * Why it exists: the starter sent the administrator to /admin/products and everyone else to
 * /client (the customer area). Both were removed in #4, and every role now shares the /admin shell
 * (AdminLayoutComponent). The default child route needs a page that every role may open; an
 * admin-only page here (e.g. Settings) would make myAuthGuard send a manager back to /admin, in a loop.
 *
 * Polica (#21): the start page shows the DASHBOARD of the logged-in role (issue #21: "dashboard is the landing page
 * after login for admin and manager"):
 *   administrator → ChainDashboardComponent (the whole chain),
 *   manager       → PharmacyDashboardComponent (their own pharmacy),
 *   pharmacist    → the welcome card, as before (issue #21 has no pharmacist dashboard; the API answers 403 to them).
 * This component only chooses which one, from the role signals of CurrentUserService (decoded from the JWT); each
 * dashboard loads its own data.
 */
@Component({
  selector: 'app-home',
  standalone: false,
  templateUrl: './home.component.html',
  styleUrl: './home.component.scss',
})
export class HomeComponent {
  protected currentUser = inject(CurrentUserService);
}
