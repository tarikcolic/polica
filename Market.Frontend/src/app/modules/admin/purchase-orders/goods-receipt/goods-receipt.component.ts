import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { AbstractControl, FormArray, FormControl, FormGroup, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import {
  GetPurchaseOrderByIdQueryDto,
  GetPurchaseOrderByIdQueryItemDto,
  PurchaseOrderStatus,
  ReceiveGoodsCommand,
} from '../../../../api-services/purchase-orders/purchase-orders-api.model';
import { PurchaseOrdersApiService } from '../../../../api-services/purchase-orders/purchase-orders-api.service';
import { SettingsApiService } from '../../../../api-services/settings/settings-api.service';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { toDateOnly } from '../../../../core/forms/date-only';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { AppValidators, CrossFieldErrorStateMatcher } from '../../../../core/forms/validators';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';
import { DialogHelperService } from '../../../shared/services/dialog-helper.service';

/** One batch row of the receipt form (one element of the FormArray). Control names = API field names. */
interface ReceiptRowForm {
  purchaseOrderItemId: FormControl<number | null>;
  lotNumber: FormControl<string>;
  manufactureDate: FormControl<Date | null>;
  expiryDate: FormControl<Date | null>;
  quantity: FormControl<number | null>;
  unitCost: FormControl<number | null>;
}

interface GoodsReceiptForm {
  deliveryNoteNumber: FormControl<string>;
  rows: FormArray<FormGroup<ReceiptRowForm>>;
}

/** Limits, the same as the backend (GoodsReceiptItemEntity / BatchEntity / PurchaseOrderEntity constraints). */
const LIMITS = {
  deliveryNoteMaxLength: 50,
  lotNumberMaxLength: 50,
  maxRows: 100,
  unitCostMax: 1_000_000,
} as const;

/**
 * Polica (#13): CROSS-FIELD validator on ONE ROW (a FormGroup), following the starter's promotion-upsert
 * (AppValidators.dateRange on the group): it compares two fields of the row, and one of them with a value from Settings.
 *   expiry <= manufacture                      → { expiryNotAfterManufacture: true }
 *   expiry <  today + minimum shelf life days  → { shelfLifeTooShort: { earliest: Date } }
 * The minimum comes from GET /api/settings (#11) and is read through a function, so the validator always uses the
 * loaded value (null until it arrives → that check is skipped; the backend checks it anyway).
 * The expiry field shows these group errors with a CrossFieldErrorStateMatcher.
 */
function receiptRowDatesValidator(minShelfLifeDays: () => number | null): ValidatorFn {
  return (group: AbstractControl): ValidationErrors | null => {
    const manufacture = group.get('manufactureDate')?.value as Date | null;
    const expiry = group.get('expiryDate')?.value as Date | null;
    if (!(expiry instanceof Date)) {
      return null; // required / parse errors are on the field itself
    }

    if (manufacture instanceof Date && expiry.getTime() <= manufacture.getTime()) {
      return { expiryNotAfterManufacture: true };
    }

    const days = minShelfLifeDays();
    if (days !== null) {
      const earliest = addDays(startOfToday(), days);
      if (expiry.getTime() < earliest.getTime()) {
        return { shelfLifeTooShort: { earliest } };
      }
    }
    return null;
  };
}

/**
 * Polica (#13): validator on the whole FormArray (it compares ROWS):
 *   - the rows of one order line together may not exceed what is still open on that line → { overDelivery: [names] }
 *   - one lot may appear only once per line → { duplicateLot: true }
 * The same rules as the backend (handler and validator), so the user sees them before posting.
 */
function receiptRowsValidator(lines: () => GetPurchaseOrderByIdQueryItemDto[]): ValidatorFn {
  return (array: AbstractControl): ValidationErrors | null => {
    const rows = (array as FormArray<FormGroup<ReceiptRowForm>>).getRawValue();
    const errors: ValidationErrors = {};

    // sum per line, compared with ordered - received
    const totals = new Map<number, number>();
    rows.forEach((row) => {
      if (row.purchaseOrderItemId && row.quantity) {
        totals.set(row.purchaseOrderItemId, (totals.get(row.purchaseOrderItemId) ?? 0) + Number(row.quantity));
      }
    });
    const over = lines()
      .filter((line) => (totals.get(line.id) ?? 0) > line.orderedQuantity - line.receivedQuantity)
      .map((line) => `${line.medicationName} ${line.medicationStrength}`);
    if (over.length) {
      errors['overDelivery'] = over;
    }

    // same (line, lot) twice
    const keys = rows
      .filter((row) => row.purchaseOrderItemId && row.lotNumber.trim())
      .map((row) => `${row.purchaseOrderItemId}|${row.lotNumber.trim().toUpperCase()}`);
    if (new Set(keys).size !== keys.length) {
      errors['duplicateLot'] = true;
    }

    return Object.keys(errors).length ? errors : null;
  };
}

/**
 * Polica (#13): /admin/purchase-orders/{id}/receive, the goods receipt page (manager or pharmacist of the order's
 * pharmacy, see purchase-orders-routing-module.ts). Step 2 of the main flow (#3).
 *
 * One receipt = one delivery note (otpremnica) with batch rows in a typed FormArray. The page starts with one row per
 * line that is still open, with the remaining quantity filled in; the user types the lot, the two dates and the unit
 * cost from the boxes and the delivery note, and can add a row (a second lot of the same line) or remove one.
 * Validation on three levels, like the backend:
 *   field  → required, lengths, quantity 1.., cost > 0, manufacture date not in the future (datepicker [max])
 *   row    → receiptRowDatesValidator (expiry after manufacture; minimum shelf life from Settings)
 *   array  → receiptRowsValidator (no over-delivery per line; one lot once per line)
 * Posting asks for confirmation first (shared confirm modal), then POST .../receipts. On 400 every server message lands
 * under its row's field ("rows[1].expiryDate" → rows.1.expiryDate); on success → back to the order's detail page.
 */
@Component({
  selector: 'app-goods-receipt',
  standalone: false,
  templateUrl: './goods-receipt.component.html',
  styleUrl: './goods-receipt.component.scss',
})
export class GoodsReceiptComponent extends BaseComponent implements OnInit, HasUnsavedChanges {
  private readonly api = inject(PurchaseOrdersApiService);
  private readonly settingsApi = inject(SettingsApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialogHelper = inject(DialogHelperService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly limits = LIMITS;

  /** The manufacture datepicker's maximum (issue #13: ManufactureDate <= today). */
  protected readonly today = startOfToday();

  /** The expiry field is "in error" also when its row group has one of these two errors. */
  protected readonly expiryMatcher = new CrossFieldErrorStateMatcher('expiryNotAfterManufacture', 'shelfLifeTooShort');

  orderId!: number;
  order: GetPurchaseOrderByIdQueryDto | null = null;

  /** Lines that still expect packs (ordered > received): the options of each row's line select. */
  openLines: GetPurchaseOrderByIdQueryItemDto[] = [];

  /** MinShelfLifeOnReceiptDays from Settings; null until loaded. */
  minShelfLifeDays: number | null = null;

  /** true while POST runs. */
  isSaving = false;

  private saved = false;

  readonly form = new FormGroup<GoodsReceiptForm>({
    deliveryNoteNumber: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(LIMITS.deliveryNoteMaxLength)],
    }),
    rows: new FormArray<FormGroup<ReceiptRowForm>>([], {
      // required: at least one row; the arrow function reads openLines when it runs, not when the form is built
      validators: [Validators.required, receiptRowsValidator(() => this.openLines)],
    }),
  });

  get rows(): FormArray<FormGroup<ReceiptRowForm>> {
    return this.form.controls.rows;
  }

  ngOnInit(): void {
    this.orderId = Number(this.route.snapshot.paramMap.get('id'));

    // The minimum shelf life for the row validator. When it arrives, the rows are validated again with it.
    this.settingsApi
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((settings) => {
        this.minShelfLifeDays = settings.minShelfLifeOnReceiptDays;
        this.rows.controls.forEach((row) => row.updateValueAndValidity());
      });

    this.loadOrder();
  }

  /** The line a row delivers, for the hint under the line select ("still to come: 6"). */
  lineOf(row: FormGroup<ReceiptRowForm>): GetPurchaseOrderByIdQueryItemDto | undefined {
    return this.openLines.find((line) => line.id === row.controls.purchaseOrderItemId.value);
  }

  /** "Dodaj seriju": a new empty row (e.g. a second lot of a line). */
  addRow(): void {
    if (this.rows.length >= LIMITS.maxRows) {
      return;
    }
    this.rows.push(this.createRow());
    this.form.markAsDirty(); // a change made in code does not mark the form dirty by itself
  }

  removeRow(index: number): void {
    this.rows.removeAt(index);
    this.form.markAsDirty();
  }

  /** Submit: validate everything, then the confirm modal, then POST. */
  onSubmit(): void {
    this.form.markAllAsTouched();
    if (this.form.invalid || this.isSaving || !this.order) {
      return;
    }

    const total = this.rows.getRawValue().reduce((sum, row) => sum + Number(row.quantity), 0);
    const params = { number: this.order.number, rows: this.rows.length, packs: total };

    this.dialogHelper
      .confirmAction('GOODS_RECEIPT.CONFIRM.TITLE', 'GOODS_RECEIPT.CONFIRM.MESSAGE', 'GOODS_RECEIPT.CONFIRM.CONFIRM', params)
      .subscribe((confirmed) => {
        if (confirmed) {
          this.post();
        }
      });
  }

  onCancel(): void {
    // unsavedChangesGuard asks first if the form was changed
    this.router.navigate(['/admin/purchase-orders', this.orderId]);
  }

  /** Used by unsavedChangesGuard (canDeactivate). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saved;
  }

  private post(): void {
    const value = this.form.getRawValue();
    // The "!" values are not null here: the validators passed.
    const command: ReceiveGoodsCommand = {
      deliveryNoteNumber: value.deliveryNoteNumber.trim(),
      rows: value.rows.map((row) => ({
        purchaseOrderItemId: row.purchaseOrderItemId!,
        lotNumber: row.lotNumber.trim(),
        manufactureDate: toDateOnly(row.manufactureDate)!,
        expiryDate: toDateOnly(row.expiryDate)!,
        quantity: Number(row.quantity),
        unitCost: Number(row.unitCost),
      })),
    };

    this.isSaving = true;
    this.errorMessage = null;

    this.api
      .receive(this.orderId, command)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.isSaving = false;
          this.saved = true;
          this.toaster.success(this.translate.instant('GOODS_RECEIPT.SUCCESS', { number: this.order!.number }));
          this.router.navigate(['/admin/purchase-orders', this.orderId]);
        },
        error: (err: HttpErrorResponse) => {
          this.isSaving = false;
          // "rows[1].expiryDate" → rows.1.expiryDate: the control names match the API, so no renames are needed.
          const message = applyServerErrors(this.form, err, this.translate);
          // 409 (order no longer open, someone received it meanwhile) has no field: it goes to the banner.
          this.errorMessage = hasServerError(this.form) ? null : message;
        },
      });
  }

  private loadOrder(): void {
    this.startLoading();

    this.api
      .getById(this.orderId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          const open = order.status === PurchaseOrderStatus.Sent || order.status === PurchaseOrderStatus.PartiallyReceived;
          if (!open) {
            // only a sent or partially received order can be received (the API would answer 409)
            this.toaster.warning(this.translate.instant('GOODS_RECEIPT.NOT_OPEN', { number: order.number }));
            this.saved = true;
            this.router.navigate(['/admin/purchase-orders', order.id]);
            return;
          }

          this.order = order;
          this.openLines = order.items.filter((item) => item.orderedQuantity > item.receivedQuantity);

          // one row per open line, with the remaining quantity as a starting value
          this.rows.clear();
          this.openLines.forEach((line) => this.rows.push(this.createRow(line)));
          this.form.markAsPristine();
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.saved = true;
          this.router.navigate(['/admin/purchase-orders']);
        },
      });
  }

  /** One row FormGroup; with a line, its select and quantity are pre-filled. */
  private createRow(line?: GetPurchaseOrderByIdQueryItemDto): FormGroup<ReceiptRowForm> {
    return new FormGroup<ReceiptRowForm>(
      {
        purchaseOrderItemId: new FormControl<number | null>(line?.id ?? null, { validators: [Validators.required] }),
        lotNumber: new FormControl('', {
          nonNullable: true,
          validators: [Validators.required, Validators.maxLength(LIMITS.lotNumberMaxLength)],
        }),
        // the datepicker's [max]="today" adds the "matDatepickerMax" error for a future day
        manufactureDate: new FormControl<Date | null>(null, { validators: [Validators.required] }),
        expiryDate: new FormControl<Date | null>(null, { validators: [Validators.required] }),
        quantity: new FormControl<number | null>(line ? line.orderedQuantity - line.receivedQuantity : null, {
          validators: [Validators.required, Validators.min(1), AppValidators.integer],
        }),
        unitCost: new FormControl<number | null>(null, {
          validators: [
            Validators.required,
            Validators.min(0.0001),
            Validators.max(LIMITS.unitCostMax),
            AppValidators.maxDecimals(4),
          ],
        }),
      },
      // the cross-field rule of the row; reads the loaded minimum through a function
      { validators: receiptRowDatesValidator(() => this.minShelfLifeDays) }
    );
  }
}

/** Today at local midnight. */
function startOfToday(): Date {
  const now = new Date();
  return new Date(now.getFullYear(), now.getMonth(), now.getDate());
}

/** A new Date `days` calendar days later (setDate handles month and year ends). */
function addDays(date: Date, days: number): Date {
  const result = new Date(date);
  result.setDate(result.getDate() + days);
  return result;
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
