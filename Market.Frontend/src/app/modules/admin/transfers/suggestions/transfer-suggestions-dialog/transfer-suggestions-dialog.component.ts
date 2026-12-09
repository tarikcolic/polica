import { Component, inject } from '@angular/core';
import { MAT_DIALOG_DATA } from '@angular/material/dialog';

/** What the caller passes to the dialog. */
export interface TransferSuggestionsDialogData {
  /** The stock item (batch in the source pharmacy) to find destinations for. */
  stockItemId: number;
  /** Packs to move; leave it out to move the whole batch (the panel then uses the batch quantity). */
  quantityToMove?: number | null;
}

/**
 * Polica (#17): a dialog that only hosts the transfer suggestion panel (TransferSuggestionsPanelComponent), so the
 * panel can be opened from a row of a list. Used on the expiry alert list (#16, "Prijedlog transfera" on a row).
 *
 * Read-only: it shows the suggestion and closes; requesting the transfer itself is the stepper of #18, which uses the
 * same panel in its step 2.
 */
@Component({
  selector: 'app-transfer-suggestions-dialog',
  standalone: false,
  templateUrl: './transfer-suggestions-dialog.component.html',
  styleUrl: './transfer-suggestions-dialog.component.scss',
})
export class TransferSuggestionsDialogComponent {
  protected readonly data = inject<TransferSuggestionsDialogData>(MAT_DIALOG_DATA);
}
