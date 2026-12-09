import { Component, inject, Input, OnInit } from '@angular/core';
import { AbstractControl, FormControl, ValidationErrors } from '@angular/forms';
import {
  catchError,
  debounceTime,
  distinctUntilChanged,
  filter,
  finalize,
  map,
  Observable,
  of,
  switchMap,
} from 'rxjs';
import { DispensableMedicationDto } from '../../../../api-services/dispenses/dispenses-api.model';
import { DispensesApiService } from '../../../../api-services/dispenses/dispenses-api.service';

/**
 * Value of a dispense line's medication control: the picked option (an object, with the available quantity and the
 * Rp. flag) once the user picks one, plain text while they type, or null when the field is empty.
 */
export type DispensablePickerValue = DispensableMedicationDto | string | null;

/** Type guard: true when a medication was PICKED from the list (not just typed). */
export function isDispensableOption(value: DispensablePickerValue): value is DispensableMedicationDto {
  return typeof value === 'object' && value !== null && typeof value.id === 'number';
}

/**
 * Validator: the medication must be chosen from the list; typed text alone has no Id to send.
 * Empty → valid here, Validators.required reports that. Error: { medicationNotSelected: true } (the same key as the
 * purchase order autocomplete, so the shared message VALIDATION.SELECT_FROM_LIST applies).
 */
export function dispensableSelectedValidator(control: AbstractControl): ValidationErrors | null {
  const value = control.value as DispensablePickerValue;
  if (value === null || value === '') {
    return null;
  }
  return isDispensableOption(value) ? null : { medicationNotSelected: true };
}

/** How many suggestions to ask the server for. */
const SUGGESTIONS = 10;

/** Wait this long after the last key press before searching (issue #15: "server-side search and debounce"). */
const SEARCH_DEBOUNCE_MS = 300;

/**
 * Polica (#15): autocomplete for the medication of one dispense line. The same technique as the purchase order line's
 * MedicationAutocompleteComponent (#12), but with a different SOURCE:
 * GET /api/dispenses/medications?q=<text>&limit=10 returns only medications the user's pharmacy can dispense now
 * (active, with usable packs: not expired, not recalled) and the number of those packs. So the pharmacist never picks
 * something that is not on the shelf, and the form can show "Dostupno: N" next to the line.
 *
 * How it works:
 *  - the parent form owns the control (line FormGroup → "medication"); this component only displays and searches;
 *  - valueChanges → only while the value is TEXT (picking an option sets an object and must not search again; the form
 *    also replaces the object to refresh its available quantity after a preview, which must not search either);
 *  - debounceTime: one request per pause in typing; distinctUntilChanged: no request for the same text twice;
 *  - switchMap: a newer search cancels the older HTTP request, so an older answer never replaces a newer one;
 *  - an empty text sends no request (the API answers 400 to an empty "q") and shows no options;
 *  - the async pipe in the template subscribes and unsubscribes automatically when the line is removed;
 *  - displayWith: the field shows "Paracetamol 500 mg" while the control holds the whole option object.
 * It is a separate component (not an @Input on the #12 one) because the options look different (quantity, Rp.) and
 * the two pages live in different lazy modules.
 */
@Component({
  selector: 'app-dispensable-medication-autocomplete',
  standalone: false,
  templateUrl: './dispensable-medication-autocomplete.component.html',
  styleUrl: './dispensable-medication-autocomplete.component.scss',
})
export class DispensableMedicationAutocompleteComponent implements OnInit {
  /** The line's control from the parent form (validators: required + dispensableSelectedValidator). */
  @Input({ required: true }) control!: FormControl<DispensablePickerValue>;

  private readonly api = inject(DispensesApiService);

  /** Suggestions for the current text; null = no search yet (the panel stays closed). */
  options$!: Observable<DispensableMedicationDto[] | null>;

  /** true while a request runs: the template shows a small spinner instead of the search icon. */
  isSearching = false;

  ngOnInit(): void {
    this.options$ = this.control.valueChanges.pipe(
      // only text is searched; an object means "picked from the list"
      filter((value): value is string => typeof value === 'string'),
      map((text) => text.trim()),
      debounceTime(SEARCH_DEBOUNCE_MS),
      distinctUntilChanged(),
      switchMap((q) => {
        if (!q) {
          return of<DispensableMedicationDto[]>([]); // nothing typed: no request, no options
        }
        this.isSearching = true;
        return this.api.searchMedications(q, SUGGESTIONS).pipe(
          // a failed search just shows no options; the field keeps working
          catchError(() => of<DispensableMedicationDto[]>([])),
          // runs when the request completes, fails or is cancelled by a newer search
          finalize(() => (this.isSearching = false))
        );
      })
    );
  }

  /** What the input shows for the control's value. */
  displayWith = (value: DispensablePickerValue): string =>
    isDispensableOption(value) ? `${value.name} ${value.strength}` : (value ?? '');
}
