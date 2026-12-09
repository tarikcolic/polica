import { NgModule } from '@angular/core';
import { SharedModule } from '../../../shared/shared-module';
import { TransferSuggestionsDialogComponent } from './transfer-suggestions-dialog/transfer-suggestions-dialog.component';
import { TransferSuggestionsPanelComponent } from './transfer-suggestions-panel/transfer-suggestions-panel.component';

/**
 * Polica (#17): the transfer destination suggestion as a reusable block: the panel and the dialog that hosts it.
 *
 * Not a page and not lazy-loaded (no routes): a feature module that needs the suggestion imports this module, the
 * same way every feature imports SharedModule. Today that is ExpiryAlertsModule (the dialog on an alert row, #16);
 * the transfer stepper (#18) imports it for its step 2. Keeping the panel here, and not inside one of those features,
 * means neither feature has to import the other.
 */
@NgModule({
  declarations: [TransferSuggestionsPanelComponent, TransferSuggestionsDialogComponent],
  imports: [SharedModule],
  exports: [TransferSuggestionsPanelComponent, TransferSuggestionsDialogComponent],
})
export class TransferSuggestionsModule {}
