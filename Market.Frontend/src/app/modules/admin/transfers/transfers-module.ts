import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { TransferSuggestionsModule } from './suggestions/transfer-suggestions-module';
import { TransferNewComponent } from './transfer-new/transfer-new.component';
import { TransferRejectDialogComponent } from './transfer-reject-dialog/transfer-reject-dialog.component';
import { TransfersRoutingModule } from './transfers-routing-module';
import { TransfersComponent } from './transfers/transfers.component';

/**
 * Polica (#18): transfers between pharmacies (step 6 of the main flow, #3): the list with the Outgoing / Incoming tabs,
 * the request stepper and the reject dialog. Lazy-loaded at /admin/transfers (admin-routing-module.ts), so its code is
 * downloaded only when someone opens the transfers. #19 adds the ship and receive actions to the same list.
 *
 * SharedModule brings Angular Material (stepper, tabs, table, autocomplete, dialog...), reactive forms, the translate
 * pipe and the shared components (status badge, empty state, field error, paginator).
 * TransferSuggestionsModule (#17) brings the suggestion panel used in step 2 of the stepper.
 */
@NgModule({
  declarations: [TransfersComponent, TransferNewComponent, TransferRejectDialogComponent],
  imports: [TransfersRoutingModule, SharedModule, TransferSuggestionsModule],
})
export class TransfersModule {}
