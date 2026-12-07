import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Observable } from 'rxjs';
import { DosageFormLookupQueryDto } from '../../../../api-services/dosage-forms/dosage-forms-api.model';
import { DosageFormsApiService } from '../../../../api-services/dosage-forms/dosage-forms-api.service';
import { ManufacturerLookupQueryDto } from '../../../../api-services/manufacturers/manufacturers-api.model';
import { ManufacturersApiService } from '../../../../api-services/manufacturers/manufacturers-api.service';
import {
  GetMedicationByIdQueryDto,
  MedicationUpsertCommand,
} from '../../../../api-services/medications/medications-api.model';
import { MedicationsApiService } from '../../../../api-services/medications/medications-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { AppValidators } from '../../../../core/forms/validators';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';
import { MEDICATION_CONSTRAINTS } from '../medication-constraints';

/** Typed form: control names = API field names. Numbers and dropdowns are null until filled in. */
interface MedicationForm {
  name: FormControl<string>;
  atcCode: FormControl<string>;
  strength: FormControl<string>;
  packSize: FormControl<number | null>;
  dosageFormId: FormControl<number | null>;
  manufacturerId: FormControl<number | null>;
  isPrescriptionOnly: FormControl<boolean>;
  minStockLevel: FormControl<number | null>;
}

/** The catalog page the form returns to (with the catalog's own query params, see navigateToList). */
const LIST_URL = '/admin/medications';

/**
 * Polica (#10): the create/edit PAGE of a medication, at /admin/medications/new and /admin/medications/{id}/edit
 * (administrator only, see medications-routing-module.ts). One component for both URLs: an ":id" means edit mode.
 *
 * Built like PharmacyUpsertComponent (#7) and SupplierUpsertComponent (#9) on BaseFormComponent:
 *   ngOnInit  builds the form, loads the manufacturer and dosage form options, then initForm(isEdit)
 *   onSubmit  (BaseFormComponent) marks all fields touched and calls save() only if the form is valid
 *   save      POST or PUT; success → snackbar and back to the catalog; a 400 puts the server's message under its
 *             field (applyServerErrors), e.g. "same name, strength and pack from this manufacturer already exists"
 *
 * Coming back to the catalog keeps its search: the catalog links here with queryParamsHandling="preserve", so this
 * page's URL carries the catalog's ?q=...&page=..., and navigateToList() passes them back.
 */
@Component({
  selector: 'app-medication-upsert',
  standalone: false,
  templateUrl: './medication-upsert.component.html',
  styleUrl: './medication-upsert.component.scss',
})
export class MedicationUpsertComponent
  extends BaseFormComponent<GetMedicationByIdQueryDto, FormGroup<MedicationForm>>
  implements OnInit, HasUnsavedChanges
{
  private readonly api = inject(MedicationsApiService);
  private readonly dosageFormsApi = inject(DosageFormsApiService);
  private readonly manufacturersApi = inject(ManufacturersApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly limits = MEDICATION_CONSTRAINTS;

  /** Id from the route in edit mode, undefined in create mode. */
  medicationId?: number;

  /** Dropdown options (GET .../lookup of the #6 code lists). */
  dosageForms: DosageFormLookupQueryDto[] = [];
  manufacturers: ManufacturerLookupQueryDto[] = [];

  /** Set after a successful save, so leaving the page right after it does not ask about unsaved changes. */
  private saved = false;

  /** true while POST/PUT runs (isLoading is also true while edit mode loads the medication). */
  get isSaving(): boolean {
    return this.isLoading && (!this.isEditMode || !!this.model);
  }

  ngOnInit(): void {
    this.form = new FormGroup<MedicationForm>({
      name: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.maxLength(this.limits.nameMaxLength)],
      }),
      atcCode: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.pattern(this.limits.atcCodePattern)],
      }),
      strength: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.maxLength(this.limits.strengthMaxLength)],
      }),
      // AppValidators.integer: whole numbers only (a pack of 2.5 tablets makes no sense)
      packSize: new FormControl<number | null>(null, {
        validators: [Validators.required, Validators.min(this.limits.packSizeMin), AppValidators.integer],
      }),
      dosageFormId: new FormControl<number | null>(null, { validators: [Validators.required] }),
      manufacturerId: new FormControl<number | null>(null, { validators: [Validators.required] }),
      isPrescriptionOnly: new FormControl(false, { nonNullable: true }),
      // 0 = no minimum; a new medication starts with 0 rather than an empty field
      minStockLevel: new FormControl<number | null>(0, {
        validators: [Validators.required, Validators.min(this.limits.minStockLevelMin), AppValidators.integer],
      }),
    });

    // Options for both modes; mat-select shows the selected value as soon as its options arrive.
    this.dosageFormsApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.dosageForms = items));

    this.manufacturersApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.manufacturers = items));

    const idParam = this.route.snapshot.paramMap.get('id');
    this.medicationId = idParam ? Number(idParam) : undefined;
    this.initForm(this.medicationId !== undefined);
  }

  /** Edit mode: fills the form with the current values. */
  protected loadData(): void {
    this.startLoading();

    this.api
      .getById(this.medicationId!)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (medication) => {
          this.model = medication;
          // reset (not setValue): the form starts pristine and untouched (no red fields, no unsaved-changes prompt)
          this.form.reset({
            name: medication.name,
            atcCode: medication.atcCode,
            strength: medication.strength,
            packSize: medication.packSize,
            dosageFormId: medication.dosageFormId,
            manufacturerId: medication.manufacturerId,
            isPrescriptionOnly: medication.isPrescriptionOnly,
            minStockLevel: medication.minStockLevel,
          });
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          // e.g. 404 for a wrong id in the URL: say why and go back to the catalog
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.navigateToList();
        },
      });
  }

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first save is still running
    }

    const value = this.form.getRawValue();
    // The same body works for POST and PUT. The "!" values are not null here: Validators.required passed.
    const command: MedicationUpsertCommand = {
      name: value.name.trim(),
      // the backend uppercases too; sending it so keeps the snackbar and the catalog the same
      atcCode: value.atcCode.trim().toUpperCase(),
      strength: value.strength.trim(),
      packSize: value.packSize!,
      dosageFormId: value.dosageFormId!,
      manufacturerId: value.manufacturerId!,
      isPrescriptionOnly: value.isPrescriptionOnly,
      minStockLevel: value.minStockLevel!,
    };

    const request$: Observable<unknown> = this.isEditMode
      ? this.api.update(this.medicationId!, command)
      : this.api.create(command);

    this.startLoading();
    request$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.saved = true;
        this.stopLoading();
        const key = this.isEditMode ? 'MEDICATIONS.UPDATED' : 'MEDICATIONS.CREATED';
        this.toaster.success(this.translate.instant(key, { name: `${command.name} ${command.strength}` }));
        this.navigateToList();
      },
      error: (err: HttpErrorResponse) => {
        const message = applyServerErrors(this.form, err, this.translate);
        // a message that landed under a field is not repeated in the banner above the form
        const shownUnderField = Object.values(this.form.controls).some((c) => c.hasError('server'));
        this.stopLoading(shownUnderField ? undefined : message);
      },
    });
  }

  onCancel(): void {
    // unsavedChangesGuard asks first if the form was changed
    this.navigateToList();
  }

  /** Used by unsavedChangesGuard (canDeactivate). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saved;
  }

  /**
   * Back to the catalog with the catalog's own query params (?q=...&page=...), which the list put on this page's URL
   * (queryParamsHandling="preserve" on its links). So the administrator lands on the same search and page.
   */
  private navigateToList(): void {
    this.router.navigate([LIST_URL], { queryParamsHandling: 'preserve' });
  }
}
