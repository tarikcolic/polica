import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { myAuthData, myAuthGuard } from '../../../core/guards/my-auth-guard';
import { unsavedChangesGuard } from '../../shared/guards/unsaved-changes.guard';
import { DispenseDetailComponent } from './dispense-detail/dispense-detail.component';
import { DispenseNewComponent } from './dispense-new/dispense-new.component';
import { DispensesComponent } from './dispenses/dispenses.component';

/**
 * Polica (#15): routes of dispensing, relative to /admin/dispenses.
 *
 * The parent route in admin-routing-module.ts lets in every logged-in role: the history and the detail are read by
 * everyone (the administrator the whole chain, staff their own pharmacy). Dispensing itself ('new') is for a manager or
 * pharmacist (the API's "PharmacyStaff" policy); the administrator has no pharmacy. The guards only hide pages; the API
 * checks the same roles and, in the handlers, the pharmacy.
 * Order of the routes: 'new' before ':id', otherwise "new" would be read as an id.
 * canDeactivate: leaving the form with unsaved lines asks for confirmation (shared guard from the starter).
 */
const routes: Routes = [
  { path: '', component: DispensesComponent },
  {
    path: 'new',
    component: DispenseNewComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requirePharmacyStaff: true }),
    canDeactivate: [unsavedChangesGuard],
  },
  { path: ':id', component: DispenseDetailComponent },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  // exporting RouterModule makes routerLink available in the components of DispensesModule
  exports: [RouterModule],
})
export class DispensesRoutingModule {}
