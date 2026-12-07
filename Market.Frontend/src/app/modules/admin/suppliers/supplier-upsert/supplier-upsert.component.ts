import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Observable } from 'rxjs';
import { CityLookupQueryDto } from '../../../../api-services/cities/cities-api.model';
import { CitiesApiService } from '../../../../api-services/cities/cities-api.service';
import {
  GetSupplierByIdQueryDto,
  SupplierUpsertCommand,
} from '../../../../api-services/suppliers/suppliers-api.model';
import { SuppliersApiService } from '../../../../api-services/suppliers/suppliers-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';
import { SUPPLIER_CONSTRAINTS } from '../supplier-constraints';
import { uniqueTaxNumberValidator } from '../validators/unique-tax-number.validator';

/** Typed form: form.controls.taxNumber.value is a string, not any. Control names = API field names. */
interface SupplierForm {
  name: FormControl<string>;
  taxNumber: FormControl<string>;
  email: FormControl<string>;
  phone: FormControl<string>;
  /** null until a city is chosen (Validators.required then fails) */
  cityId: FormControl<number | null>;
  address: FormControl<string>;
}

/** Where the page returns to after Save or Cancel. */
const LIST_URL = '/admin/suppliers';

/**
 * Polica (#9): the create/edit PAGE of a supplier, at /admin/suppliers/new and /admin/suppliers/{id}/edit
 * (suppliers-routing-module.ts). One component for both URLs: an ":id" in the route means edit mode.
 *
 * Built like PharmacyUpsertComponent (#7) on top of BaseFormComponent:
 *   ngOnInit  reads the id, builds the form (with the async JIB validator), loads the city options, then
 *             initForm(isEdit) calls loadData() in edit mode
 *   onSubmit  (BaseFormComponent) marks all fields touched and calls save() only if the form is valid and not
 *             pending (= the JIB check is not still running)
 *   save      POST or PUT; success → snackbar and back to the list; a 400 puts the server's message under its field
 *             (applyServerErrors), e.g. a JIB that another admin took after the live check
 *
 * New in #9: the JIB field has an ASYNC validator (uniqueTaxNumberValidator) that asks the server whether the JIB is
 * free while the administrator types, so a duplicate is shown under the field before Save.
 */
@Component({
  selector: 'app-supplier-upsert',
  standalone: false,
  templateUrl: './supplier-upsert.component.html',
  styleUrl: './supplier-upsert.component.scss',
})
export class SupplierUpsertComponent
  extends BaseFormComponent<GetSupplierByIdQueryDto, FormGroup<SupplierForm>>
  implements OnInit, HasUnsavedChanges
{
  private readonly api = inject(SuppliersApiService);
  private readonly citiesApi = inject(CitiesApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly limits = SUPPLIER_CONSTRAINTS;

  /** Id from the route in edit mode, undefined in create mode. */
  supplierId?: number;

  /** Options of the city dropdown (GET /api/cities/lookup). */
  cities: CityLookupQueryDto[] = [];

  /** Set after a successful save, so leaving the page right after it does not ask about unsaved changes. */
  private saved = false;

  /** true while POST/PUT runs (isLoading is also true while edit mode loads the supplier). */
  get isSaving(): boolean {
    return this.isLoading && (!this.isEditMode || !!this.model);
  }

  ngOnInit(): void {
    // The id is read BEFORE the form is built: the async JIB validator needs it as excludeId in edit mode.
    const idParam = this.route.snapshot.paramMap.get('id');
    this.supplierId = idParam ? Number(idParam) : undefined;

    this.form = new FormGroup<SupplierForm>({
      name: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.maxLength(this.limits.nameMaxLength)],
      }),
      taxNumber: new FormControl('', {
        nonNullable: true,
        // sync validators first: the async one runs only when these pass (no server call for "123" or "")
        validators: [Validators.required, Validators.pattern(this.limits.taxNumberPattern)],
        asyncValidators: [uniqueTaxNumberValidator(this.api, this.supplierId)],
      }),
      email: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.email, Validators.maxLength(this.limits.emailMaxLength)],
      }),
      phone: new FormControl('', {
        nonNullable: true,
        validators: [
          Validators.required,
          Validators.maxLength(this.limits.phoneMaxLength),
          Validators.pattern(this.limits.phonePattern),
        ],
      }),
      cityId: new FormControl<number | null>(null, { validators: [Validators.required] }),
      address: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.maxLength(this.limits.addressMaxLength)],
      }),
    });

    // City options are needed in both modes; mat-select shows the selected city as soon as the options arrive.
    this.citiesApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((cities) => (this.cities = cities));

    this.initForm(this.supplierId !== undefined);
  }

  /** Edit mode: fills the form with the current values. */
  protected loadData(): void {
    this.startLoading();

    this.api
      .getById(this.supplierId!)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (supplier) => {
          this.model = supplier;
          // reset (not setValue): the form starts pristine, so no field is red, the unsaved-changes guard does not
          // ask, and the async JIB validator skips its server call (it returns at once for a pristine control).
          this.form.reset({
            name: supplier.name,
            taxNumber: supplier.taxNumber,
            email: supplier.email,
            phone: supplier.phone,
            cityId: supplier.cityId,
            address: supplier.address,
          });
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          // e.g. 404 for a wrong id in the URL: say why and go back to the list
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.router.navigate([LIST_URL]);
        },
      });
  }

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first save is still running
    }

    const value = this.form.getRawValue();
    // The same body works for POST and PUT (both commands have the same fields).
    const command: SupplierUpsertCommand = {
      name: value.name.trim(),
      taxNumber: value.taxNumber.trim(),
      email: value.email.trim(),
      phone: value.phone.trim(),
      cityId: value.cityId!, // not null here: Validators.required passed
      address: value.address.trim(),
    };

    const request$: Observable<unknown> = this.isEditMode
      ? this.api.update(this.supplierId!, command)
      : this.api.create(command);

    this.startLoading();
    request$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.saved = true;
        this.stopLoading();
        const key = this.isEditMode ? 'SUPPLIERS.UPDATED' : 'SUPPLIERS.CREATED';
        this.toaster.success(this.translate.instant(key, { name: command.name }));
        this.router.navigate([LIST_URL]);
      },
      error: (err: HttpErrorResponse) => {
        const message = applyServerErrors(this.form, err, this.translate);
        // a message that landed under a field is not repeated in the banner above the form;
        // the banner is for everything else (no network, 404, 409 from the database index, 500...)
        const shownUnderField = Object.values(this.form.controls).some((c) => c.hasError('server'));
        this.stopLoading(shownUnderField ? undefined : message);
      },
    });
  }

  onCancel(): void {
    // unsavedChangesGuard asks first if the form was changed
    this.router.navigate([LIST_URL]);
  }

  /** Used by unsavedChangesGuard (canDeactivate). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saved;
  }
}
