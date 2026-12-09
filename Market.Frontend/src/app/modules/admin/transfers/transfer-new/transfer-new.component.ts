import { Component, DestroyRef, inject, OnInit, ViewChild } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ValidationErrors, ValidatorFn, Validators } from '@angular/forms';
import { MatStepper } from '@angular/material/stepper';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { catchError, debounceTime, distinctUntilChanged, filter, map, of, switchMap, tap } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { ListStockQueryDto, ListStockRequest } from '../../../../api-services/stock/stock-api.model';
import { StockApiService } from '../../../../api-services/stock/stock-api.service';
import { GetTransferSourceQueryDto } from '../../../../api-services/transfers/transfers-api.model';
import { TransfersApiService } from '../../../../api-services/transfers/transfers-api.service';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { AppValidators } from '../../../../core/forms/validators';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';
import { requiredTrimmed, TRANSFER_CONSTRAINTS } from '../transfer-constraints';

/** Wait this long after the last key press before searching the stock (as in the other autocompletes). */
const SEARCH_DEBOUNCE_MS = 300;

/** The batch search starts at this many characters (one letter would match half the stock). */
const SEARCH_MIN_LENGTH = 2;

/** How many batches the search offers at once. */
const SEARCH_PAGE_SIZE = 10;

/** Step 1: the chosen stock item (filled from the picker or the URL) and the packs to move. */
interface BatchStepForm {
  stockItemId: FormControl<number | null>;
  quantity: FormControl<number | null>;
}

/** Step 2: the destination pharmacy (the select, or a row of the suggestion panel). */
interface DestinationStepForm {
  toPharmacyId: FormControl<number | null>;
}

/** Step 3: why. */
interface ReasonStepForm {
  reason: FormControl<string>;
}

/**
 * Polica (#18): /admin/transfers/new, the transfer request as a three-step Material stepper, following the starter's
 * `checkout` (issue #18: "Stepper following checkout"). Manager only (transfers-routing-module.ts; the API checks it
 * again).
 *
 *   1. Serija i količina   – pick a batch of the own pharmacy (autocomplete over the stock overview's API) or arrive with
 *                            it from an alert row / the stock overview (?stockItemId=…, "request from an alert row
 *                            prefills the batch"). GET /api/transfers/source/{id} returns its AVAILABLE quantity (on the
 *                            shelf minus what open transfers already promised): the maximum of the quantity field.
 *   2. Odredište           – the destination select (active pharmacies except our own) and, below it, the suggestion
 *                            panel of #17 for this batch and quantity; a click on a suggestion picks that pharmacy.
 *   3. Razlog i potvrda    – the reason, a summary of the whole request, and "Pošalji zahtjev" → POST /api/transfers.
 *
 * As in checkout, the stepper is "linear": each step has its own form ([stepControl]) and the next step opens only when
 * that form is valid. A 400 from the server lands under its field in the step it belongs to, and the stepper jumps back
 * to that step. Nothing about stock changes here: the request only promises packs (they move at Ship / Receive, #19).
 */
@Component({
  selector: 'app-transfer-new',
  standalone: false,
  templateUrl: './transfer-new.component.html',
  styleUrl: './transfer-new.component.scss',
})
export class TransferNewComponent extends BaseComponent implements OnInit, HasUnsavedChanges {
  private readonly api = inject(TransfersApiService);
  private readonly stockApi = inject(StockApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** The stepper itself, to jump back to the step of a server field error. */
  @ViewChild(MatStepper) private stepper?: MatStepper;

  protected readonly reasonMaxLength = TRANSFER_CONSTRAINTS.reasonMaxLength;

  /**
   * Group validator of step 1: the chosen batch must be movable (not expired, not recalled, at least one pack available).
   * The answer of the source query decides it, so this reads this.source; the step cannot be completed otherwise, and
   * the template says why.
   */
  private readonly sourceMovableValidator: ValidatorFn = (): ValidationErrors | null =>
    this.source && !this.source.canBeMoved ? { cannotMove: true } : null;

  readonly batchForm = new FormGroup<BatchStepForm>(
    {
      stockItemId: new FormControl<number | null>(null, Validators.required),
      // the maximum (available packs) is added when the batch is known: see applySource()
      quantity: new FormControl<number | null>(null, [Validators.required, Validators.min(1), AppValidators.integer]),
    },
    { validators: this.sourceMovableValidator }
  );

  readonly destinationForm = new FormGroup<DestinationStepForm>({
    toPharmacyId: new FormControl<number | null>(null, Validators.required),
  });

  readonly reasonForm = new FormGroup<ReasonStepForm>({
    reason: new FormControl('', {
      nonNullable: true,
      validators: [requiredTrimmed, Validators.maxLength(this.reasonMaxLength)],
    }),
  });

  /** The text typed into the batch search, or the picked row (mat-autocomplete puts the option's value here). */
  readonly batchSearch = new FormControl<string | ListStockQueryDto>('', { nonNullable: true });

  /** Batches offered by the search (own pharmacy, packs on the shelf). */
  batchOptions: ListStockQueryDto[] = [];
  searchingBatches = false;

  /** The chosen batch as the source query returned it; null = none chosen yet. */
  source: GetTransferSourceQueryDto | null = null;
  loadingSource = false;
  /** Why the batch could not be loaded (403 another pharmacy, 404); shown in step 1. */
  sourceError: string | null = null;

  /** All active pharmacies (lookup); the destination select leaves our own out (see destinations). */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** true after a successful request: leaving the page then asks nothing (unsaved changes guard). */
  private saved = false;

  /** Destination options: every active pharmacy except the source (issue #18: "destination different from the source"). */
  get destinations(): PharmacyLookupQueryDto[] {
    return this.pharmacies.filter((pharmacy) => pharmacy.id !== this.source?.pharmacyId);
  }

  /** The packs typed in step 1 (null while empty); the suggestion panel compares its estimates with it. */
  get quantity(): number | null {
    const value = this.batchForm.controls.quantity.value;
    return value === null || `${value}` === '' ? null : Number(value);
  }

  /** "AP-03 Apoteka Grbavica" of the chosen destination, for the summary of step 3. */
  get destinationName(): string {
    const pharmacy = this.pharmacies.find((x) => x.id === this.destinationForm.controls.toPharmacyId.value);
    return pharmacy ? `${pharmacy.code} ${pharmacy.name}` : '—';
  }

  ngOnInit(): void {
    this.pharmaciesApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.pharmacies = items));

    this.watchBatchSearch();

    // Prefill from an alert row (#16) or the stock overview (#14): /admin/transfers/new?stockItemId=123.
    const stockItemId = Number(this.route.snapshot.queryParamMap.get('stockItemId'));
    if (stockItemId > 0) {
      this.loadSource(stockItemId);
    }
  }

  /** Unsaved changes guard: anything typed or picked by the user, until the request is sent. */
  hasUnsavedChanges(): boolean {
    return (
      !this.saved &&
      (this.batchSearch.dirty || this.batchForm.dirty || this.destinationForm.dirty || this.reasonForm.dirty)
    );
  }

  // === Step 1: the batch ===

  /** Shown in the search field for a picked row or for the text being typed. */
  readonly displayBatch = (value: string | ListStockQueryDto | null): string =>
    typeof value === 'string' || value === null ? (value ?? '') : `${value.medicationName} ${value.medicationStrength} · ${value.lotNumber}`;

  /** (optionSelected) of the autocomplete: load the batch's available quantity. */
  onBatchPicked(row: ListStockQueryDto): void {
    this.loadSource(row.id);
  }

  // === Step 2: the destination ===

  /** A click on a suggestion row (#17 panel) picks that pharmacy in the select. */
  onSuggestionPicked(pharmacyId: number): void {
    const control = this.destinationForm.controls.toPharmacyId;
    control.setValue(pharmacyId);
    control.markAsDirty();
    control.markAsTouched();
  }

  // === Step 3: send ===

  /** "Pošalji zahtjev": POST /api/transfers; on success back to the list (outgoing tab) with a snackbar. */
  submit(): void {
    if (this.isLoading) {
      return;
    }

    const forms = [this.batchForm, this.destinationForm, this.reasonForm];
    if (forms.some((form) => form.invalid)) {
      forms.forEach((form) => form.markAllAsTouched());
      return;
    }

    const payload = {
      stockItemId: this.batchForm.controls.stockItemId.value!,
      toPharmacyId: this.destinationForm.controls.toPharmacyId.value!,
      quantity: this.quantity!,
      // trimmed here and again on the server (StockTransferEntity.Request)
      reason: this.reasonForm.controls.reason.value.trim(),
    };

    this.startLoading();
    // Deliberately without takeUntilDestroyed: once the request is sent, the snackbar and the navigation should follow.
    this.api.request(payload).subscribe({
      next: () => {
        this.saved = true;
        this.toaster.success(
          this.translate.instant('TRANSFERS.NEW.SUCCESS', {
            quantity: payload.quantity,
            lot: this.source?.lotNumber,
            to: this.destinationName,
          })
        );
        // the outgoing tab (the default) shows the new transfer on top, status "Zatražen"
        this.router.navigate(['/admin/transfers']);
      },
      error: (err: HttpErrorResponse) => {
        // Every field error goes under its own field: stockItemId / quantity in step 1, toPharmacyId in step 2, reason in
        // step 3. (applyServerErrors skips fields that are not in the given form.)
        const message = applyServerErrors(this.batchForm, err, this.translate);
        applyServerErrors(this.destinationForm, err, this.translate);
        applyServerErrors(this.reasonForm, err, this.translate);

        // Back to the first step that now has an error, so the user sees it (e.g. a colleague requested packs of the
        // same batch meanwhile and fewer are available now).
        const firstInvalid = forms.findIndex((form) => form.invalid);
        if (this.stepper && firstInvalid >= 0 && firstInvalid < forms.length - 1) {
          this.stepper.selectedIndex = firstInvalid;
        }
        this.stopLoading(message);
      },
    });
  }

  // === Helpers ===

  /**
   * Typing in the batch search → GET /api/stock?search=… (own pharmacy, only batches with packs, earliest expiry
   * first). Typing again after a batch was picked clears the choice (the text no longer names that batch).
   * switchMap cancels a search that is still running when a newer text arrives.
   */
  private watchBatchSearch(): void {
    this.batchSearch.valueChanges
      .pipe(
        // a picked option (object) is handled by onBatchPicked; only typed text searches
        filter((value): value is string => typeof value === 'string'),
        tap(() => this.clearSource()),
        map((text) => text.trim()),
        debounceTime(SEARCH_DEBOUNCE_MS),
        distinctUntilChanged(),
        switchMap((text) => {
          if (text.length < SEARCH_MIN_LENGTH) {
            return of([] as ListStockQueryDto[]);
          }
          const request = new ListStockRequest();
          request.search = text;
          request.includeZeroQuantity = false;
          request.sortBy = 'ExpiryDate';
          request.paging.pageSize = SEARCH_PAGE_SIZE;

          this.searchingBatches = true;
          return this.stockApi.list(request).pipe(
            map((page) => page.items),
            // a failed search just offers nothing (errorLoggingInterceptor already showed the error)
            catchError(() => of([] as ListStockQueryDto[]))
          );
        }),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((rows) => {
        this.searchingBatches = false;
        this.batchOptions = rows;
      });
  }

  /** GET /api/transfers/source/{id}: the batch with its available quantity. 403 / 404 → message in step 1. */
  private loadSource(stockItemId: number): void {
    this.loadingSource = true;
    this.sourceError = null;

    this.api
      .source(stockItemId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (source) => {
          this.loadingSource = false;
          this.applySource(source);
        },
        error: (err: HttpErrorResponse) => {
          this.loadingSource = false;
          this.clearSource();
          this.sourceError = getErrorMessage(err, this.translate);
        },
      });
  }

  /**
   * The batch is known: remember it, put it into step 1's form, and set the quantity's maximum to the available packs.
   * The quantity starts at ALL available packs (an alert usually means "move the batch"); the manager can lower it.
   */
  private applySource(source: GetTransferSourceQueryDto): void {
    this.source = source;

    // the search field shows the chosen batch (emitEvent: false → no new search, no clearing)
    this.batchSearch.setValue(`${source.medicationName} ${source.medicationStrength} · ${source.lotNumber}`, {
      emitEvent: false,
    });

    const quantity = this.batchForm.controls.quantity;
    quantity.setValidators([
      Validators.required,
      Validators.min(1),
      AppValidators.integer,
      Validators.max(source.availableQuantity),
    ]);
    this.batchForm.controls.stockItemId.setValue(source.stockItemId);
    quantity.setValue(source.canBeMoved ? source.availableQuantity : null);
    // the group validator (sourceMovableValidator) reads this.source: run it again
    this.batchForm.updateValueAndValidity();
  }

  /** No batch chosen (the user types a new search, or the source could not be loaded). */
  private clearSource(): void {
    if (!this.source && this.batchForm.controls.stockItemId.value === null) {
      return;
    }
    this.source = null;
    this.batchForm.controls.stockItemId.setValue(null);
    this.batchForm.controls.quantity.setValue(null);
    this.batchForm.updateValueAndValidity();
  }
}
