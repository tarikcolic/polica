import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { myAuthData, myAuthGuard } from '../../../core/guards/my-auth-guard';
import { unsavedChangesGuard } from '../../shared/guards/unsaved-changes.guard';
import { MedicationUpsertComponent } from './medication-upsert/medication-upsert.component';
import { MedicationsComponent } from './medications/medications.component';

/**
 * Polica (#10): routes of the catalog, relative to /admin/medications.
 *
 * Unlike pharmacies, employees and suppliers, the parent route in admin-routing-module.ts has NO administrator check:
 * issue #10 says every role reads the catalog. So the check sits here, only on the two form pages. (The guard only
 * hides pages; the API rejects a non-admin create/update with 403 anyway.)
 * canDeactivate: leaving the form with unsaved changes asks for confirmation (shared guard from the starter).
 */
const routes: Routes = [
  // the search page: every logged-in role; its state lives in the query string (?q=...&page=...)
  { path: '', component: MedicationsComponent },
  {
    path: 'new',
    component: MedicationUpsertComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requireAdmin: true }),
    canDeactivate: [unsavedChangesGuard],
  },
  {
    path: ':id/edit',
    component: MedicationUpsertComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requireAdmin: true }),
    canDeactivate: [unsavedChangesGuard],
  },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  // exporting RouterModule makes routerLink available in the components of MedicationsModule
  exports: [RouterModule],
})
export class MedicationsRoutingModule {}
