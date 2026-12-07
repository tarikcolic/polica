import { AbstractControl, AsyncValidatorFn, ValidationErrors } from '@angular/forms';
import { catchError, map, Observable, of, switchMap, timer } from 'rxjs';
import { SuppliersApiService } from '../../../../api-services/suppliers/suppliers-api.service';

/** Wait this long after the last key press before asking the server (the "debounce"). */
const CHECK_DELAY_MS = 400;

/**
 * Polica (#9): ASYNC validator – the supplier's JIB must be unique; it asks the server while the user types.
 * Adapted from the starter's unique-product-name.validator (products/validators).
 *
 *   taxNumber: new FormControl('', {
 *     validators: [Validators.required, Validators.pattern(...)],
 *     asyncValidators: [uniqueTaxNumberValidator(api, supplierId)]
 *   })
 *
 * How it works:
 * - Angular runs an async validator only when ALL sync validators of the control pass, so an empty JIB or one that is
 *   not 13 digits never reaches the server (the backend would answer 400 to it anyway).
 * - While it waits, the control (and the form) is PENDING: the template shows a spinner and "Provjera JIB-a…", and the
 *   Save button is disabled (form.pending).
 * - On every new value Angular UNSUBSCRIBES from the previous run of the validator. timer(CHECK_DELAY_MS) before the
 *   HTTP call therefore works as a debounce: while the user keeps typing, each timer is cancelled before it fires, and
 *   the request is sent only after a pause. switchMap starts the HTTP call when the timer fires.
 * - Error: { taxNumberTaken: true } → message SUPPLIERS.FORM.TAX_NUMBER_TAKEN (app-fit-field-error).
 *
 * The server stays the source of truth: create/update check the same rule again (400 on "taxNumber"), because another
 * administrator can take the JIB between this check and Save, and the API can be called without this form.
 *
 * @param excludeId edit mode: the id of the supplier being edited (it is not a duplicate of itself)
 */
export function uniqueTaxNumberValidator(
  api: SuppliersApiService,
  excludeId?: number | null
): AsyncValidatorFn {
  return (control: AbstractControl): Observable<ValidationErrors | null> => {
    const value = String(control.value ?? '').trim();

    // unchanged JIB (e.g. right after the edit form is filled with reset()) → no call
    if (!value || control.pristine) {
      return of(null);
    }

    return timer(CHECK_DELAY_MS).pipe(
      switchMap(() => api.checkTaxNumberAvailable({ value, excludeId: excludeId ?? null })),
      map((response) => (response.available ? null : { taxNumberTaken: true })),
      // the check failed (network, server): do not block the form; the server checks again on save
      catchError(() => of(null))
    );
  };
}
