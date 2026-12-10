import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';

import { AdminLayoutComponent } from './admin-layout/admin-layout.component';
import {MyProfileComponent} from '../account/my-profile/my-profile.component';
import {AdminSettingsComponent} from './admin-settings/admin-settings.component';
import { HomeComponent } from './home/home.component';
import { UiKitComponent } from './ui-kit/ui-kit.component';
import { myAuthData, myAuthGuard } from '../../core/guards/my-auth-guard';
import { unsavedChangesGuard } from '../shared/guards/unsaved-changes.guard';

/**
 * Polica (#4): child routes of the shared staff shell.
 *
 * app-routing-module.ts only checks that the user is logged in (any role) before this module loads.
 * Pages for a specific role add their own guard here; e.g. Settings is for the chain administrator only.
 * When a role check fails, myAuthGuard redirects to CurrentUserService.getDefaultRoute() (= /admin),
 * which is the home page below, open to every role.
 *
 * The guard only hides pages in the UI. The backend checks the role again on every endpoint
 * (policies and handler checks), because anyone can call the API directly.
 */
const routes: Routes = [
  {
    path: '',
    component: AdminLayoutComponent,
    children: [
      // HOME – default page for every role (replaced by the dashboard in #21)
      {
        path: '',
        component: HomeComponent,
        pathMatch: 'full',
      },

      // APPLICATION SETTINGS (#11) – chain administrator only. canDeactivate: leaving the settings form with unsaved
      // changes asks for confirmation (AdminSettingsComponent.hasUnsavedChanges).
      {
        path: 'settings',
        component: AdminSettingsComponent,
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAdmin: true }),
        canDeactivate: [unsavedChangesGuard],
      },

      // UI KIT (#5) – chain administrator only, not in the menu: sample of the regional formats and the
      // shared components (SharedModule) for development and review; open it by typing /admin/ui-kit
      {
        path: 'ui-kit',
        component: UiKitComponent,
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAdmin: true }),
      },

      // CODE LISTS (#6) – chain administrator only: manufacturers, dosage forms, write-off reasons.
      // Lazy-loaded module with its own child routes (code-lists/code-lists-routing-module.ts); the guard
      // here covers all of them. Other roles still read the lists through the API (dropdowns in #10, #20).
      {
        path: 'code-lists',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAdmin: true }),
        loadChildren: () =>
          import('./code-lists/code-lists-module').then(m => m.CodeListsModule),
      },

      // PHARMACIES (#7) – chain administrator only: list, /new and /:id/edit
      // (pharmacies/pharmacies-routing-module.ts). Other roles read pharmacies only through the API lookup.
      {
        path: 'pharmacies',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAdmin: true }),
        loadChildren: () =>
          import('./pharmacies/pharmacies-module').then(m => m.PharmaciesModule),
      },

      // EMPLOYEES (#8) – chain administrator only: list, /new and /:id/edit (employees/employees-routing-module.ts).
      // The guard only hides the page; the API answers 403 to anyone else as well (EmployeesController).
      {
        path: 'employees',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAdmin: true }),
        loadChildren: () =>
          import('./employees/employees-module').then(m => m.EmployeesModule),
      },

      // SUPPLIERS (#9) – chain administrator only in the UI: list, /new and /:id/edit
      // (suppliers/suppliers-routing-module.ts). A manager reads suppliers only through the API (lookup in the
      // purchase order form, #12); the API checks the roles itself (SuppliersController).
      {
        path: 'suppliers',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAdmin: true }),
        loadChildren: () =>
          import('./suppliers/suppliers-module').then(m => m.SuppliersModule),
      },

      // MEDICATION CATALOG (#10) – EVERY role reads it (issue #10), so no administrator check here: the search page is
      // open to all logged-in users, and medications-routing-module.ts puts the admin check on /new and /:id/edit.
      {
        path: 'medications',
        loadChildren: () =>
          import('./medications/medications-module').then(m => m.MedicationsModule),
      },

      // PURCHASE ORDERS (#12) – every role reads them: the administrator the whole chain, a manager and (since #13,
      // goods receipt) a pharmacist their own pharmacy. purchase-orders-routing-module.ts adds the role checks of the
      // create/edit pages (manager) and the receive page (manager or pharmacist). The API applies the same rules
      // (PurchaseOrdersController and its handlers).
      {
        path: 'purchase-orders',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAuth: true }),
        loadChildren: () =>
          import('./purchase-orders/purchase-orders-module').then(m => m.PurchaseOrdersModule),
      },

      // STOCK OVERVIEW (#14) – every role: a manager or pharmacist sees the own pharmacy's stock, the administrator the
      // whole chain with a pharmacy filter. The API decides what each user gets (StockController and its handlers);
      // editing the shelf location is offered only to pharmacy staff (the "PharmacyStaff" policy on the API).
      {
        path: 'stock',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAuth: true }),
        loadChildren: () =>
          import('./stock/stock-module').then(m => m.StockModule),
      },

      // DISPENSING (#15) – every role reads the history (a manager or pharmacist their own pharmacy, the administrator
      // the whole chain); dispenses-routing-module.ts adds the "manager or pharmacist" check to the /new page. The API
      // applies the same rules (DispensesController and its handlers).
      {
        path: 'dispenses',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAuth: true }),
        loadChildren: () =>
          import('./dispenses/dispenses-module').then(m => m.DispensesModule),
      },

      // EXPIRY ALERTS (#16) – every role: a manager or pharmacist sees and acknowledges their own pharmacy's alerts, the
      // administrator reads the whole chain and can run the job on demand. The API checks the roles itself
      // (ExpiryAlertsController and its handlers).
      {
        path: 'expiry-alerts',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAuth: true }),
        loadChildren: () =>
          import('./expiry-alerts/expiry-alerts-module').then(m => m.ExpiryAlertsModule),
      },

      // TRANSFERS (#18) – every role reads them (a manager or pharmacist the transfers from or to their own pharmacy, the
      // administrator the whole chain); transfers-routing-module.ts adds the manager check to the request stepper (/new).
      // The API applies the same rules (TransfersController and its handlers).
      {
        path: 'transfers',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAuth: true }),
        loadChildren: () =>
          import('./transfers/transfers-module').then(m => m.TransfersModule),
      },

      // WRITE-OFFS (#20) – every role reads the list (own pharmacy for staff, the whole chain for the administrator);
      // write-offs-routing-module.ts adds requireAdminOrManager to the loss report (/losses). The API applies the same
      // rules (WriteOffsController and its handlers).
      {
        path: 'write-offs',
        canActivate: [myAuthGuard],
        data: myAuthData({ requireAuth: true }),
        loadChildren: () =>
          import('./write-offs/write-offs-module').then(m => m.WriteOffsModule),
      },

      // MY PROFILE – every role (page declared in AccountModule)
      {
        path: 'profile',
        component: MyProfileComponent,
      },

      // unknown address inside /admin (e.g. an old /admin/products bookmark) → home
      {
        path: '**',
        redirectTo: '',
      },
    ],
  },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  exports: [RouterModule],
})
export class AdminRoutingModule {}
