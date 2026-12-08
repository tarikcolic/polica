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
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { map, Observable } from 'rxjs';
import {
  GetPurchaseOrderByIdQueryDto,
  GetPurchaseOrderByIdQueryItemDto,
  PurchaseOrderStatus,
  PurchaseOrderUpsertCommand,
} from '../../../../api-services/purchase-orders/purchase-orders-api.model';
import { PurchaseOrdersApiService } from '../../../../api-services/purchase-orders/purchase-orders-api.service';
import { SupplierLookupQueryDto } from '../../../../api-services/suppliers/suppliers-api.model';
import { SuppliersApiService } from '../../../../api-services/suppliers/suppliers-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { fromDateOnly, toDateOnly } from '../../../../core/forms/date-only';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { AppValidators } from '../../../../core/forms/validators';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';
import {
  isMedicationOption,
  MedicationPickerValue,
  medicationSelectedValidator,
} from '../medication-autocomplete/medication-autocomplete.component';
import { PURCHASE_ORDER_CONSTRAINTS } from '../purchase-order-constraints';

/** One line of the form (one element of the FormArray). */
interface PurchaseOrderLineForm {
  /** the picked medication (object) or the text being typed; see MedicationAutocompleteComponent */
  medication: FormControl<MedicationPickerValue>;
  orderedQuantity: FormControl<number | null>;
}

/** The whole form: header fields + the typed FormArray of lines (master-detail). */
interface PurchaseOrderForm {
  supplierId: FormControl<number | null>;
  expectedAt: FormControl<Date | null>;
  note: FormControl<string>;
  items: FormArray<FormGroup<PurchaseOrderLineForm>>;
}

/**
 * Validator on the FormArray (it compares ROWS, so it cannot sit on one control): the same medication must not be in
 * two lines. Issue #12 rule "no duplicate medication"; the backend rejects it too. Error on the array:
 * { duplicateMedication: true }, shown under the lines.
 */
function uniqueMedicationsValidator(control: AbstractControl): ValidationErrors | null {
  const ids = (control.value as { medication: MedicationPickerValue }[])
    .map((line) => line.medication)
    .filter(isMedicationOption)
    .map((medication) => medication.id);
  // a Set keeps each Id once: fewer elements than Ids = a duplicate
  return new Set(ids).size === ids.length ? null : { duplicateMedication: true };
}

/**
 * Polica (#12): the create/edit PAGE of a draft purchase order, at /admin/purchase-orders/new and
 * /admin/purchase-orders/{id}/edit (manager only, see purchase-orders-routing-module.ts). One component for both URLs:
 * an ":id" means edit mode.
 *
 * Master-detail form following the starter's order-edit:
 *   header (master): supplier (dropdown of ACTIVE suppliers), expected delivery day (datepicker, not before today),
 *                    note
 *   lines (detail):  a typed FormArray; every element is a FormGroup with a medication (server-side autocomplete)
 *                    and a quantity in packs; "Dodaj stavku" / delete icon add and remove rows
 * The array has its own validators: Validators.required (at least one line) and uniqueMedicationsValidator.
 *
 * Built on BaseFormComponent like the other Polica form pages:
 *   ngOnInit  builds the form, loads the suppliers, then initForm(isEdit) → loadData() in edit mode
 *   onSubmit  (BaseFormComponent) marks everything touched and calls save() only when the form is valid
 *   save      POST (new draft) or PUT (whole new state) → snackbar → the order's detail page, where it can be sent
 * Only a DRAFT can be edited: a sent order opened here goes straight back to its detail page.
 */
@Component({
  selector: 'app-purchase-order-edit',
  standalone: false,
  templateUrl: './purchase-order-edit.component.html',
  styleUrl: './purchase-order-edit.component.scss',
})
export class PurchaseOrderEditComponent
  extends BaseFormComponent<GetPurchaseOrderByIdQueryDto, FormGroup<PurchaseOrderForm>>
  implements OnInit, HasUnsavedChanges
{
  private readonly api = inject(PurchaseOrdersApiService);
  private readonly suppliersApi = inject(SuppliersApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly limits = PURCHASE_ORDER_CONSTRAINTS;

  /** Earliest day the datepicker offers (issue #12: the expected date is not in the past). Local midnight. */
  protected readonly today = startOfToday();

  /** Id from the route in edit mode, undefined in create mode. */
  orderId?: number;

  /** Options of the supplier dropdown. */
  suppliers: SupplierLookupQueryDto[] = [];

  /** Set after a successful save, so leaving the page right after it does not ask about unsaved changes. */
  private saved = false;

  /** Shortcut for the template and the methods below. */
  get items(): FormArray<FormGroup<PurchaseOrderLineForm>> {
    return this.form.controls.items;
  }

  /** true while POST/PUT runs (isLoading is also true while edit mode loads the order). */
  get isSaving(): boolean {
    return this.isLoading && (!this.isEditMode || !!this.model);
  }

  ngOnInit(): void {
    this.form = new FormGroup<PurchaseOrderForm>({
      supplierId: new FormControl<number | null>(null, { validators: [Validators.required] }),
      // the datepicker's [min]="today" adds its own validator (error "matDatepickerMin") for a past day
      expectedAt: new FormControl<Date | null>(null, { validators: [Validators.required] }),
      note: new FormControl('', {
        nonNullable: true,
        validators: [Validators.maxLength(this.limits.noteMaxLength)],
      }),
      items: new FormArray<FormGroup<PurchaseOrderLineForm>>([], {
        // required on a FormArray: an empty array counts as "no value" → { required: true }
        validators: [Validators.required, uniqueMedicationsValidator],
      }),
    });

    this.loadSuppliers();

    const idParam = this.route.snapshot.paramMap.get('id');
    this.orderId = idParam ? Number(idParam) : undefined;

    if (this.orderId === undefined) {
      // a new order starts with one empty line, ready to be filled in
      this.items.push(this.createLine());
    }

    this.initForm(this.orderId !== undefined);
  }

  /** Edit mode: loads the order and fills the form (header + one FormGroup per line). */
  protected loadData(): void {
    this.startLoading();

    this.api
      .getById(this.orderId!)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          if (order.status !== PurchaseOrderStatus.Draft) {
            // only a draft can be edited (the API would answer 409 on save): show the read-only view instead
            this.toaster.warning(this.translate.instant('PURCHASE_ORDERS.FORM.NOT_DRAFT', { number: order.number }));
            this.saved = true; // nothing to lose
            this.router.navigate(['/admin/purchase-orders', order.id]);
            return;
          }

          this.model = order;
          this.addCurrentSupplierOption(order);

          this.items.clear();
          order.items.forEach((item) => this.items.push(this.createLine(item)));

          // reset (not setValue): the form starts pristine and untouched (no red fields, no unsaved-changes prompt).
          // The lines were pushed above; reset with an "items" array fills their values in the same order.
          this.form.reset({
            supplierId: order.supplierId,
            expectedAt: fromDateOnly(order.expectedAt),
            note: order.note ?? '',
            items: order.items.map((item) => ({
              medication: toMedicationOption(item),
              orderedQuantity: item.orderedQuantity,
            })),
          });
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          // e.g. 404 for a wrong id, 403 for another pharmacy's order: say why and go back to the list
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.saved = true;
          this.router.navigate(['/admin/purchase-orders']);
        },
      });
  }

  /** "Dodaj stavku": a new empty line at the end. */
  addLine(): void {
    if (this.items.length >= this.limits.maxLines) {
      return;
    }
    this.items.push(this.createLine());
    // a change made in code does not mark the form dirty by itself; the unsaved-changes guard needs it
    this.form.markAsDirty();
  }

  /** Delete icon of a line. */
  removeLine(index: number): void {
    this.items.removeAt(index);
    this.form.markAsDirty();
  }

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first save is still running
    }

    const value = this.form.getRawValue();
    // The "!" values are not null here: the validators passed (required, medication picked from the list).
    const command: PurchaseOrderUpsertCommand = {
      supplierId: value.supplierId!,
      expectedAt: toDateOnly(value.expectedAt)!,
      note: value.note.trim() || null,
      items: value.items.map((line) => ({
        medicationId: isMedicationOption(line.medication) ? line.medication.id : 0,
        orderedQuantity: line.orderedQuantity!,
      })),
    };

    // POST returns { id } of the new draft; PUT returns nothing, the id is already known.
    const request$: Observable<number> = this.isEditMode
      ? this.api.update(this.orderId!, command).pipe(map(() => this.orderId!))
      : this.api.create(command).pipe(map((created) => created.id));

    this.startLoading();
    request$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (id) => {
        this.saved = true;
        this.stopLoading();
        this.toaster.success(
          this.translate.instant(this.isEditMode ? 'PURCHASE_ORDERS.UPDATED' : 'PURCHASE_ORDERS.CREATED')
        );
        // the detail page shows the saved draft with its number and the "Send" button
        this.router.navigate(['/admin/purchase-orders', id]);
      },
      error: (err: HttpErrorResponse) => {
        // The server names a line's medication "items[i].medicationId"; in this form that control is
        // "items.i.medication" (it holds the picked option), so the last part of the path is renamed.
        const message = applyServerErrors(this.form, err, this.translate, { medicationId: 'medication' });
        // a message that landed under a field is not repeated in the banner above the form
        this.stopLoading(hasServerError(this.form) ? undefined : message);
      },
    });
  }

  onCancel(): void {
    // unsavedChangesGuard asks first if the form was changed
    if (this.isEditMode) {
      this.router.navigate(['/admin/purchase-orders', this.orderId]);
    } else {
      this.router.navigate(['/admin/purchase-orders']);
    }
  }

  /** Used by unsavedChangesGuard (canDeactivate). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saved;
  }

  /** Options of the supplier dropdown: ACTIVE suppliers only (issue #9: an inactive one is not offered). */
  private loadSuppliers(): void {
    this.suppliersApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => {
        this.suppliers = items;
        if (this.model) {
          this.addCurrentSupplierOption(this.model);
        }
      });
  }

  /**
   * A draft whose supplier was deactivated after it was saved still shows that supplier's name in the dropdown (the
   * lookup no longer contains it). Saving then returns the server's "supplier deactivated" error under the field, and
   * the manager picks another supplier.
   */
  private addCurrentSupplierOption(order: GetPurchaseOrderByIdQueryDto): void {
    if (this.suppliers.length && !this.suppliers.some((s) => s.id === order.supplierId)) {
      this.suppliers = [...this.suppliers, { id: order.supplierId, name: order.supplierName, taxNumber: '' }];
    }
  }

  /** One line FormGroup, empty or filled from an existing line. */
  private createLine(item?: GetPurchaseOrderByIdQueryItemDto): FormGroup<PurchaseOrderLineForm> {
    return new FormGroup<PurchaseOrderLineForm>({
      medication: new FormControl<MedicationPickerValue>(item ? toMedicationOption(item) : null, {
        validators: [Validators.required, medicationSelectedValidator],
      }),
      orderedQuantity: new FormControl<number | null>(item?.orderedQuantity ?? 1, {
        validators: [
          Validators.required,
          Validators.min(this.limits.quantityMin),
          Validators.max(this.limits.quantityMax),
          AppValidators.integer,
        ],
      }),
    });
  }
}

/** A saved line → the option object the autocomplete shows ("Paracetamol 500 mg"). */
function toMedicationOption(item: GetPurchaseOrderByIdQueryItemDto): MedicationPickerValue {
  return { id: item.medicationId, name: item.medicationName, strength: item.medicationStrength, atcCode: item.atcCode };
}

/** Today at local midnight, the datepicker's minimum. */
function startOfToday(): Date {
  const now = new Date();
  return new Date(now.getFullYear(), now.getMonth(), now.getDate());
}

/** true when any control of the form, also inside the FormArray, carries a server error (see applyServerErrors). */
function hasServerError(control: AbstractControl): boolean {
  if (control.hasError('server')) {
    return true;
  }
  if (control instanceof FormGroup || control instanceof FormArray) {
    return Object.values(control.controls).some((child: AbstractControl) => hasServerError(child));
  }
  return false;
}
