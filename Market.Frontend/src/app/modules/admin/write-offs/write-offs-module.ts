import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { LossReportComponent } from './loss-report/loss-report.component';
import { WriteOffRejectDialogComponent } from './write-off-reject-dialog/write-off-reject-dialog.component';
import { WriteOffsRoutingModule } from './write-offs-routing-module';
import { WriteOffsComponent } from './write-offs/write-offs.component';

/**
 * Polica (#20): write-offs (step 7 of the main flow, #3): the list with the manager's approve / reject, the reject
 * dialog and the loss report. Lazy-loaded at /admin/write-offs (admin-routing-module.ts). The propose dialog lives in
 * WriteOffProposeModule, because the stock overview and the alert list open it.
 */
@NgModule({
  declarations: [WriteOffsComponent, WriteOffRejectDialogComponent, LossReportComponent],
  imports: [WriteOffsRoutingModule, SharedModule],
})
export class WriteOffsModule {}
