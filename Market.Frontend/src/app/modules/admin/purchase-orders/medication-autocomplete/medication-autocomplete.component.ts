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
import { MedicationSearchResultDto } from '../../../../api-services/medications/medications-api.model';
import { MedicationsApiService } from '../../../../api-services/medications/medications-api.service';

/**
 * Value of a line's medication control: the chosen option (an object) once the user picks one from the list,
 * plain text while they are typing, or null when the field is empty.
 */
export type MedicationPickerValue = MedicationSearchResultDto | string | null;

/** Type guard: true when a medication was PICKED (not just typed). */
export function isMedicationOption(value: MedicationPickerValue): value is MedicationSearchResultDto {
  return typeof value === 'object' && value !== null && typeof value.id === 'number';
}

/**
 * Validator: the medication must be chosen from the list; typed text alone is not enough (it has no Id to send).
 * Empty → valid here, Validators.required reports that. Error: { medicationNotSelected: true }.
 */
export function medicationSelectedValidator(control: AbstractControl): ValidationErrors | null {
  const value = control.value as MedicationPickerValue;
  if (value === null || value === '') {
    return null;
  }
  return isMedicationOption(value) ? null : { medicationNotSelected: true };
}

/** How many suggestions to ask the server for. */
const SUGGESTIONS = 10;

/** Wait this long after the last key press before searching. */
const SEARCH_DEBOUNCE_MS = 300;

/**
 * Polica (#12): autocomplete for the medication of one purchase order line, built like the starter's
 * product-autocomplete (order-edit) on mat-autocomplete with a SERVER-side search.
 *
 * The catalog may hold hundreds of medications, so they are not all loaded into a mat-select. Instead, after a pause in
 * typing, GET /api/medications/search?q=<text>&limit=10 (#10) returns up to 10 ACTIVE medications whose name contains
 * the text or whose ATC code starts with it. Only active ones: issue #10's rule "inactive medications are not offered in
 * PO lines" lives in that endpoint.
 *
 * How it works:
 *  - the parent form owns the control (line FormGroup → "medication"); this component only displays and searches;
 *  - valueChanges → only while the value is TEXT (picking an option sets an object and must not search again);
 *  - debounceTime: one request per pause in typing; distinctUntilChanged: no request for the same text twice;
 *  - switchMap: a newer search cancels the older HTTP request, so an older answer can never replace a newer one;
 *  - an empty text sends no request (the API answers 400 to an empty "q") and shows no options;
 *  - the async pipe in the template subscribes and unsubscribes automatically when the line is removed;
 *  - displayWith: the field shows "Paracetamol 500 mg" while the control holds the whole option object.
 */
@Component({
  selector: 'app-medication-autocomplete',
  standalone: false,
  templateUrl: './medication-autocomplete.component.html',
  styleUrl: './medication-autocomplete.component.scss',
})
export class MedicationAutocompleteComponent implements OnInit {
  /** The line's control from the parent form (validators: required + medicationSelectedValidator). */
  @Input({ required: true }) control!: FormControl<MedicationPickerValue>;

  private readonly api = inject(MedicationsApiService);

  /** Suggestions for the current text; null = no search yet (the panel stays closed). */
  options$!: Observable<MedicationSearchResultDto[] | null>;

  /** true while a request runs: the template shows a small spinner instead of the search icon. */
  isSearching = false;

  ngOnInit(): void {
    this.options$ = this.control.valueChanges.pipe(
      // only text is searched; an object means "just picked from the list"
      filter((value): value is string => typeof value === 'string'),
      map((text) => text.trim()),
      debounceTime(SEARCH_DEBOUNCE_MS),
      distinctUntilChanged(),
      switchMap((q) => {
        if (!q) {
          return of<MedicationSearchResultDto[]>([]); // nothing typed: no request, no options
        }
        this.isSearching = true;
        return this.api.search(q, SUGGESTIONS).pipe(
          // a failed search just shows no options; the field keeps working
          catchError(() => of<MedicationSearchResultDto[]>([])),
          // runs when the request completes, fails or is cancelled by a newer search
          finalize(() => (this.isSearching = false))
        );
      })
    );
  }

  /** What the input shows for the control's value. */
  displayWith = (value: MedicationPickerValue): string =>
    isMedicationOption(value) ? `${value.name} ${value.strength}` : (value ?? '');
}
