import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { myAuthData, myAuthGuard } from '../../../core/guards/my-auth-guard';
import { LossReportComponent } from './loss-report/loss-report.component';
import { WriteOffsComponent } from './write-offs/write-offs.component';

/**
 * Polica (#20): routes of the write-offs, relative to /admin/write-offs.
 *
 * The parent route (admin-routing-module.ts) lets in every logged-in role: the list is read by all of them. The loss
 * report is for the administrator and managers (the API's "AdminOrManager" policy), so it adds requireAdminOrManager.
 * The guards only hide pages; the API checks the same roles.
 */
const routes: Routes = [
  { path: '', component: WriteOffsComponent },
  {
    path: 'losses',
    component: LossReportComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requireAdminOrManager: true }),
  },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  exports: [RouterModule],
})
export class WriteOffsRoutingModule {}
