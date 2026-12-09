import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
  AbstractControl,
  FormArray,
  FormControl,
  FormGroup,
  ValidationErrors,
  Validators,
} from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import {
  CreateDispenseCommand,
  DispenseLineInput,
  DispenseType,
  PreviewDispenseQueryDto,
} from '../../../../api-services/dispenses/dispenses-api.model';
import { DispensesApiService } from '../../../../api-services/dispenses/dispenses-api.service';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { AppValidators, CrossFieldErrorStateMatcher } from '../../../../core/forms/validators';
import { ToasterService } from '../../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';
import {
  DispensablePickerValue,
  dispensableSelectedValidator,
  isDispensableOption,
} from '../dispensable-medication-autocomplete/dispensable-medication-autocomplete.component';
import {
  DispenseConfirmDialogComponent,
  DispenseConfirmDialogData,
} from '../dispense-confirm-dialog/dispense-confirm-dialog.component';
import { DISPENSE_CONSTRAINTS } from '../dispense-constraints';
import { DISPENSE_TYPES, dispenseTypeLook } from '../dispense-type';

/** One requested line (one element of the FormArray): the picked medication and the packs. */
interface DispenseLineForm {
  /** the picked option (with availableQuantity and isPrescriptionOnly) or the text being typed */
  medication: FormControl<DispensablePickerValue>;
  quantity: FormControl<number | null>;
}

/** The whole form: header (type, prescription number) + the typed FormArray of lines. */
interface DispenseForm {
  type: FormControl<DispenseType>;
  prescriptionNumber: FormControl<string>;
  lines: FormArray<FormGroup<DispenseLineForm>>;
}

/**
 * Validator on ONE LINE (a FormGroup; it compares two fields): the packs may not exceed the usable packs of the picked
 * medication, which came with the autocomplete option (and are refreshed after every preview).
 * Error on the line group: { exceedsAvailable: { available: N } }; the quantity field shows it (CrossFieldErrorStateMatcher).
 * The backend's allocator is the real check (another pharmacist may dispense in the meantime); this only stops an
 * obviously short request before it is sent.
 */
function quantityWithinAvailableValidator(group: AbstractControl): ValidationErrors | null {
  const medication = group.get('medication')?.value as DispensablePickerValue;
  const quantity = group.get('quantity')?.value as number | null;
  if (!isDispensableOption(medication) || quantity === null || `${quantity}` === '') {
    return null; // nothing picked or nothing typed yet: required reports that
  }
  return Number(quantity) > medication.availableQuantity
    ? { exceedsAvailable: { available: medication.availableQuantity } }
    : null;
}

/**
 * Validator on the FormArray (it compares LINES): one medication only once. The same rule as the backend's
 * DispenseLinesValidator: the allocator runs once per line, so two lines of one medication could together take more
 * than there is. Error on the array: { duplicateMedication: true }.
 */
function uniqueMedicationsValidator(array: AbstractControl): ValidationErrors | null {
  const ids = (array.value as { medication: DispensablePickerValue }[])
    .map((line) => line.medication)
    .filter(isDispensableOption)
    .map((medication) => medication.id);
  return new Set(ids).size !== ids.length ? { duplicateMedication: true } : null;
}

/**
 * Validator on the WHOLE FORM (it compares the header with the lines), issue #15: "any line with IsPrescriptionOnly →
 * Type must be Prescription". Error on the form: { prescriptionRequired: ['Name strength', ...] }, shown under the type
 * toggle. The same rule is checked by CreateDispenseCommandHandler (that check is the one that counts).
 */
function prescriptionOnlyValidator(form: AbstractControl): ValidationErrors | null {
  const type = form.get('type')?.value as DispenseType;
  if (type === DispenseType.Prescription) {
    return null;
  }
  const lines = (form.get('lines')?.value ?? []) as { medication: DispensablePickerValue }[];
  const names = lines
    .map((line) => line.medication)
    .filter(isDispensableOption)
    .filter((medication) => medication.isPrescriptionOnly)
    .map((medication) => `${medication.name} ${medication.strength}`);
  return names.length ? { prescriptionRequired: names } : null;
}

/**
 * Polica (#15): /admin/dispenses/new, dispensing by FEFO (manager or pharmacist, see dispenses-routing-module.ts).
 * Step 3 of the main flow (#3).
 *
 * The pharmacist chooses the TYPE (on prescription / over the counter), types the prescription number when needed, and
 * adds lines of (medication, packs). There is no batch field: the server's FEFO allocator picks the lots.
 * Validation on three levels, like the backend:
 *   field → required, prescription number required only for "Na recept" (switched when the type changes), quantity
 *           1..1000 and whole, medication picked from the list
 *   line  → quantityWithinAvailableValidator (not more than "Dostupno: N")
 *   array / form → uniqueMedicationsValidator, prescriptionOnlyValidator
 *
 * "Izdaj" (submit) flow:
 *   1) POST /api/dispenses/preview (the same allocation the real dispense will do, nothing saved);
 *   2) every line's available quantity is refreshed from the preview; if a line is no longer covered (someone dispensed
 *      meanwhile), its quantity field turns red and the flow stops there;
 *   3) otherwise the confirm modal shows which lots will be used (DispenseConfirmDialogComponent);
 *   4) "Potvrdi" → POST /api/dispenses → toast and the new dispense's detail page.
 * Errors: 400 → under the line's field ("lines[1].quantity" → lines.1.quantity; "lines[0].medicationId" → the
 * medication control); 409 (the same stock was changed at the same moment) → the banner, and the user simply presses
 * "Izdaj" again, which loads a fresh preview.
 */
@Component({
  selector: 'app-dispense-new',
  standalone: false,
  templateUrl: './dispense-new.component.html',
  styleUrl: './dispense-new.component.scss',
})
export class DispenseNewComponent extends BaseComponent implements OnInit, HasUnsavedChanges {
  private readonly api = inject(DispensesApiService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly limits = DISPENSE_CONSTRAINTS;
  protected readonly types = DISPENSE_TYPES;
  protected readonly typeLook = dispenseTypeLook;
  /** The enum itself, so the template can write Type.Prescription instead of the number 1. */
  protected readonly Type = DispenseType;

  /** The quantity field is "in error" also when its LINE has this group error. */
  protected readonly quantityMatcher = new CrossFieldErrorStateMatcher('exceedsAvailable');

  /** true while the preview or the create request runs: the buttons are disabled (no double dispense). */
  isWorking = false;

  /** Set after a successful dispense, so leaving the page does not ask "discard changes?". */
  private saved = false;

  readonly form = new FormGroup<DispenseForm>(
    {
      // Over the counter is the more common case at the counter; the user switches to "Na recept" when needed.
      type: new FormControl<DispenseType>(DispenseType.OverTheCounter, { nonNullable: true }),
      prescriptionNumber: new FormControl('', {
        nonNullable: true,
        validators: [Validators.maxLength(DISPENSE_CONSTRAINTS.prescriptionNumberMaxLength)],
      }),
      lines: new FormArray<FormGroup<DispenseLineForm>>([], {
        // required on a FormArray: an empty array counts as "no value" → { required: true }
        validators: [Validators.required, uniqueMedicationsValidator],
      }),
    },
    // the cross-field rule between the header (type) and the lines (Rp. medications)
    { validators: [prescriptionOnlyValidator] }
  );

  get lines(): FormArray<FormGroup<DispenseLineForm>> {
    return this.form.controls.lines;
  }

  get isPrescription(): boolean {
    return this.form.controls.type.value === DispenseType.Prescription;
  }

  ngOnInit(): void {
    // The form starts with one empty line, so the user can start typing right away.
    this.lines.push(this.createLine());

    // Issue #15: "Type Prescription → PrescriptionNumber required". A CONDITIONAL validator: Validators.required is added
    // to the number only while the type is "Na recept", and removed again for "Bez recepta" (the backend validator has
    // the same When(...) condition). updateValueAndValidity re-runs the validators with the new set.
    this.form.controls.type.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((type) => {
      const number = this.form.controls.prescriptionNumber;
      if (type === DispenseType.Prescription) {
        number.addValidators(Validators.required);
      } else {
        number.removeValidators(Validators.required);
      }
      number.updateValueAndValidity();
    });
  }

  /** The picked option of a line (for the "Dostupno: N" hint and the Rp. badge), or null while nothing is picked. */
  optionOf(line: FormGroup<DispenseLineForm>) {
    const value = line.controls.medication.value;
    return isDispensableOption(value) ? value : null;
  }

  /** "Dodaj stavku": a new empty line. */
  addLine(): void {
    if (this.lines.length >= DISPENSE_CONSTRAINTS.maxLines) {
      return;
    }
    this.lines.push(this.createLine());
    this.form.markAsDirty(); // a change made in code does not mark the form dirty by itself
  }

  removeLine(index: number): void {
    this.lines.removeAt(index);
    this.form.markAsDirty();
  }

  /** "Izdaj": validate, load the allocation preview, then the confirm modal (see the class comment). */
  onSubmit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.isWorking) {
      return;
    }

    this.isWorking = true;
    this.errorMessage = null;

    this.api
      .preview({ lines: this.toLineInputs() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (preview) => {
          this.isWorking = false;
          this.applyPreview(preview);

          // Step 2: a line is no longer covered (stock changed since the autocomplete) → the refreshed available
          // quantity makes that line invalid, its field turns red, and nothing is dispensed.
          if (!preview.allCovered || this.form.invalid) {
            this.form.markAllAsTouched();
            this.errorMessage = this.translate.instant('DISPENSES.FORM.STOCK_CHANGED');
            return;
          }

          this.openConfirm(preview);
        },
        error: (err: HttpErrorResponse) => {
          this.isWorking = false;
          this.showServerError(err);
        },
      });
  }

  onCancel(): void {
    // unsavedChangesGuard asks first if the form was changed
    this.router.navigate(['/admin/dispenses']);
  }

  /** Used by unsavedChangesGuard (canDeactivate). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saved;
  }

  /** Step 3: the confirm modal with the lots; "Potvrdi" → step 4. */
  private openConfirm(preview: PreviewDispenseQueryDto): void {
    const value = this.form.getRawValue();

    this.dialog
      .open<DispenseConfirmDialogComponent, DispenseConfirmDialogData, boolean>(DispenseConfirmDialogComponent, {
        width: '640px',
        maxWidth: '95vw',
        data: {
          preview,
          type: value.type,
          prescriptionNumber: this.isPrescription ? value.prescriptionNumber.trim() : null,
        },
      })
      .afterClosed()
      .subscribe((confirmed) => {
        if (confirmed) {
          this.create();
        }
      });
  }

  /** Step 4: POST /api/dispenses. The server allocates again on fresh data and saves everything in one transaction. */
  private create(): void {
    const value = this.form.getRawValue();
    const command: CreateDispenseCommand = {
      type: value.type,
      // over the counter no number is sent (the backend would ignore it anyway)
      prescriptionNumber: this.isPrescription ? value.prescriptionNumber.trim() : null,
      lines: this.toLineInputs(),
    };

    this.isWorking = true;
    this.errorMessage = null;

    this.api
      .create(command)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ id }) => {
          this.isWorking = false;
          this.saved = true;
          this.toaster.success(this.translate.instant('DISPENSES.SUCCESS'));
          this.router.navigate(['/admin/dispenses', id]);
        },
        error: (err: HttpErrorResponse) => {
          this.isWorking = false;
          this.showServerError(err);
        },
      });
  }

  /**
   * After a preview: every line's option gets the CURRENT available quantity, so quantityWithinAvailableValidator and
   * the "Dostupno: N" hint use fresh numbers. setValue with a new object (not a mutation), so Angular re-runs the
   * validators; the autocomplete ignores it, because it only searches when the value is text.
   */
  private applyPreview(preview: PreviewDispenseQueryDto): void {
    for (const line of this.lines.controls) {
      const option = this.optionOf(line);
      const fresh = option && preview.lines.find((x) => x.medicationId === option.id);
      if (option && fresh && fresh.availableQuantity !== option.availableQuantity) {
        line.controls.medication.setValue({ ...option, availableQuantity: fresh.availableQuantity });
      }
    }
  }

  /**
   * 400 → each message under its line's field. The server names a line's medication "lines[i].medicationId"; in this
   * form that control is "lines.i.medication" (it holds the picked option), so the last part of the path is renamed.
   * A message without a field (409 "stock changed", 403) goes to the banner above the form.
   */
  private showServerError(err: HttpErrorResponse): void {
    const message = applyServerErrors(this.form, err, this.translate, { medicationId: 'medication' });
    this.errorMessage = hasServerError(this.form) ? null : message;
  }

  /** Form lines → API lines. Called only after the validators passed, so every line has a picked medication. */
  private toLineInputs(): DispenseLineInput[] {
    return this.lines.controls.map((line) => ({
      medicationId: isDispensableOption(line.controls.medication.value) ? line.controls.medication.value.id : 0,
      quantity: Number(line.controls.quantity.value),
    }));
  }

  /** One line FormGroup: medication (required, picked from the list) and quantity (1..1000, whole). */
  private createLine(): FormGroup<DispenseLineForm> {
    return new FormGroup<DispenseLineForm>(
      {
        medication: new FormControl<DispensablePickerValue>(null, {
          validators: [Validators.required, dispensableSelectedValidator],
        }),
        quantity: new FormControl<number | null>(1, {
          validators: [
            Validators.required,
            Validators.min(DISPENSE_CONSTRAINTS.quantityMin),
            Validators.max(DISPENSE_CONSTRAINTS.quantityMax),
            AppValidators.integer,
          ],
        }),
      },
      { validators: [quantityWithinAvailableValidator] }
    );
  }
}

/** true when any control, also inside the FormArray, carries a server error (see applyServerErrors). */
function hasServerError(control: AbstractControl): boolean {
  if (control.hasError('server')) {
    return true;
  }
  if (control instanceof FormGroup || control instanceof FormArray) {
    return Object.values(control.controls).some((child: AbstractControl) => hasServerError(child));
  }
  return false;
}
