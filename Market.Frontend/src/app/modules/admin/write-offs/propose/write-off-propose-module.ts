import { NgModule } from '@angular/core';
import { SharedModule } from '../../../shared/shared-module';
import { WriteOffProposeDialogComponent } from './write-off-propose-dialog.component';

/**
 * Polica (#20): the "Predloži otpis" dialog in a small module of its own, because two other screens open it (issue #20:
 * "Propose write-off from the alert list (#16) and the stock overview (#14)"): StockModule and ExpiryAlertsModule
 * import it, the same way they import TransferSuggestionsModule (#17). It is not part of WriteOffsModule, so opening
 * the dialog does not download the write-off list and the loss report.
 */
@NgModule({
  declarations: [WriteOffProposeDialogComponent],
  imports: [SharedModule],
  exports: [WriteOffProposeDialogComponent],
})
export class WriteOffProposeModule {}
