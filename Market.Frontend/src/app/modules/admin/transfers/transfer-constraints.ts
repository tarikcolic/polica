import { AbstractControl, ValidationErrors } from '@angular/forms';

/**
 * Polica (#18): limits of a transfer, the same numbers as the backend's StockTransferEntity.Constraints (used by the
 * request and reject validators and by the database columns nvarchar(500)).
 *
 * The stepper (reason) and the reject dialog (note) use them as a validator and as the textarea's maxlength. The
 * backend checks the same rules again, because the API can be called without this UI.
 */
export const TRANSFER_CONSTRAINTS = {
  reasonMaxLength: 500,
  rejectionNoteMaxLength: 500,
} as const;

/**
 * Polica (#18): "required" for a free text that the backend TRIMS (reason, rejection note): only spaces count as empty,
 * exactly as the backend's validators and StockTransferEntity see it. Returns the same { required: true } error as
 * Validators.required, so the field shows the usual "Polje je obavezno" message.
 */
export function requiredTrimmed(control: AbstractControl): ValidationErrors | null {
  const value = control.value as string | null;
  return value && value.trim().length > 0 ? null : { required: true };
}
