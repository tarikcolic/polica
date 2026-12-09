import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { myAuthData, myAuthGuard } from '../../../core/guards/my-auth-guard';
import { unsavedChangesGuard } from '../../shared/guards/unsaved-changes.guard';
import { TransferNewComponent } from './transfer-new/transfer-new.component';
import { TransfersComponent } from './transfers/transfers.component';

/**
 * Polica (#18): routes of the transfers, relative to /admin/transfers.
 *
 * The parent route in admin-routing-module.ts lets in every logged-in role (the list is read by all of them). Requesting
 * a transfer is for a manager only, so the stepper adds requireManager here (the API's "Manager" policy). The guards only
 * hide pages; the API checks the same roles and, in the handlers, the pharmacy.
 * The list's tab is a query parameter (?tab=incoming), and the stepper's batch too (new?stockItemId=…), not routes.
 * canDeactivate: leaving the stepper with unsaved input asks for confirmation (shared guard from the starter).
 */
const routes: Routes = [
  { path: '', component: TransfersComponent },
  {
    path: 'new',
    component: TransferNewComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requireManager: true }),
    canDeactivate: [unsavedChangesGuard],
  },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  // exporting RouterModule makes routerLink available in the components of TransfersModule
  exports: [RouterModule],
})
export class TransfersRoutingModule {}
