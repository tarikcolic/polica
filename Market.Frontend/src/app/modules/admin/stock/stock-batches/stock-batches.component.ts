import { Component, computed, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { Sort } from '@angular/material/sort';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { debounceTime, map, Subscription } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { AppSettingsDto } from '../../../../api-services/settings/settings-api.model';
import { SettingsApiService } from '../../../../api-services/settings/settings-api.service';
import {
  ExpiryAlertLevel,
  ListStockQueryDto,
  ListStockRequest,
  StockSortBy,
} from '../../../../api-services/stock/stock-api.model';
import { StockApiService } from '../../../../api-services/stock/stock-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { fromDateOnly, toDateOnly } from '../../../../core/forms/date-only';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { EXPIRY_ALERT_LEVELS, expiryBadge, levelName } from '../expiry-badge';
import {
  ShelfLocationDialogComponent,
  ShelfLocationDialogData,
} from '../shelf-location-dialog/shelf-location-dialog.component';
import { readStockUrlState, StockUrlState, toStockQueryParams } from '../stock-url-state';
import {
  WriteOffProposeDialogComponent,
  WriteOffProposeDialogData,
} from '../../write-offs/propose/write-off-propose-dialog.component';

/** Wait this long after the last key press before the search text goes into the URL (as in the catalog, #10). */
const SEARCH_DEBOUNCE_MS = 400;

/** mat-table column id ↔ backend sort column. "daysLeft" sorts like "expiryDate" (fewer days = earlier expiry). */
const SORT_COLUMNS: Record<string, StockSortBy> = {
  medication: 'Medication',
  expiryDate: 'ExpiryDate',
  daysLeft: 'ExpiryDate',
  quantity: 'Quantity',
  value: 'Value',
};

/**
 * Polica (#14): the "Serije" tab of /admin/stock: every batch on the shelves, one row per stock item, with days left
 * (badge coloured by the Settings thresholds), quantity, average cost, value and shelf location.
 *
 * The URL is the SOURCE OF TRUTH, as in the medication catalog (#10). Data flows in one direction only:
 *
 *   user action (type, pick a filter, sort, page) ──► updateUrl() ──► router changes the URL
 *                                                                       │
 *   loadPagedData() ◄── request built from the URL ◄── queryParamMap emits (also on refresh and Back/Forward)
 *
 * Who sees what is decided by the BACKEND (ListStockQueryHandler): a manager or pharmacist always gets their own
 * pharmacy; the administrator the whole chain, with a pharmacy filter and column that only the administrator sees here.
 * The row menu ("Uredi lokaciju") is shown to a manager or pharmacist; the administrator only reads.
 */
@Component({
  selector: 'app-stock-batches',
  standalone: false,
  templateUrl: './stock-batches.component.html',
  styleUrl: './stock-batches.component.scss',
})
export class StockBatchesComponent extends BaseListPagedComponent<ListStockQueryDto, ListStockRequest> implements OnInit {
  private readonly api = inject(StockApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly settingsApi = inject(SettingsApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly currentUser = inject(CurrentUserService);

  /** Signals from the decoded JWT; they only shape the UI, the API decides what is allowed. */
  readonly isAdmin = this.currentUser.isAdmin;
  /** Manager or pharmacist: works in the pharmacy, so may change the shelf location (the "PharmacyStaff" policy). */
  readonly isStaff = computed(() => this.currentUser.isManager() || this.currentUser.isEmployee());
  /** Polica (#18): only a manager requests a transfer (the API's "Manager" policy on POST api/transfers). */
  readonly isManager = this.currentUser.isManager;

  readonly alertLevels = EXPIRY_ALERT_LEVELS;
  readonly expiryBadge = expiryBadge;
  readonly levelName = levelName;

  /** The search box. It writes to the URL (debounced); the URL writes back to it with emitEvent: false. */
  readonly searchControl = new FormControl('', { nonNullable: true });

  /** The "expires on or before" datepicker; it writes "yyyy-MM-dd" to the URL. */
  readonly expiryToControl = new FormControl<Date | null>(null);

  /** Pharmacy filter options (administrator only). */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** The thresholds, only to show the day ranges in the level filter ("31–90 dana"); null until loaded. */
  settings: AppSettingsDto | null = null;

  /** The state read from the URL last time (the filters and the sort headers show it). */
  state!: StockUrlState;

  /** false until the first page arrives: the template shows the table skeleton instead of an empty table. */
  hasLoaded = false;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    this.request = new ListStockRequest();
  }

  /** Table columns: the pharmacy only for the administrator (whole chain), the row menu only for pharmacy staff. */
  get displayedColumns(): string[] {
    const columns = ['medication', 'atcCode', 'lotNumber', 'expiryDate', 'daysLeft', 'quantity', 'averageUnitCost', 'value', 'shelfLocation'];
    if (this.isAdmin()) {
      columns.unshift('pharmacy');
    }
    if (this.isStaff()) {
      columns.push('actions');
    }
    return columns;
  }

  /** The mat-sort header that shows the arrow, derived from the URL state. */
  get sortColumn(): string {
    return Object.keys(SORT_COLUMNS).find((key) => SORT_COLUMNS[key] === this.state.sortBy) ?? 'expiryDate';
  }

  /** true when any filter is set; the empty state then offers "clear filters". */
  get hasFilters(): boolean {
    const s = this.state;
    return !!s.q || !!s.expiryTo || s.alertLevel != null || s.includeZeroQuantity || s.pharmacyId != null;
  }

  ngOnInit(): void {
    this.loadFilterOptions();

    // 1) URL → state → request → load. Emits once right away, then on every change (our own updateUrl(),
    //    Back/Forward, a link). The ONLY place that loads the list.
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.state = readStockUrlState(params);
      this.applyStateToRequest(this.state);
      // emitEvent: false → the URL updates the controls without triggering their valueChanges (no loop)
      this.searchControl.setValue(this.state.q, { emitEvent: false });
      this.expiryToControl.setValue(fromDateOnly(this.state.expiryTo), { emitEvent: false });
      this.loadPagedData();
    });

    // 2) typing → URL, after a pause; a new search starts on page 1
    this.searchControl.valueChanges
      .pipe(
        map((text) => text.trim()),
        debounceTime(SEARCH_DEBOUNCE_MS),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((q) => {
        if (q !== this.state.q) {
          this.updateUrl({ q, page: 1 });
        }
      });

    // 3) a picked (or cleared) day → "yyyy-MM-dd" in the URL; text that is not a date gives null (no filter)
    this.expiryToControl.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((date) => {
      this.updateUrl({ expiryTo: toDateOnly(date), page: 1 });
    });
  }

  protected loadPagedData(): void {
    // A newer load replaces one still running: unsubscribing cancels the older HTTP request, so an older response
    // can never overwrite the rows of a newer one.
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .list(this.request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          // stopLoading() first: handlePageResult() may call goToPage() (the page in the URL does not exist)
          this.stopLoading();
          this.hasLoaded = true;
          this.handlePageResult(page);
        },
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** "Pokušaj ponovo" after a failed load (the URL did not change, so load directly). */
  retry(): void {
    this.loadPagedData();
  }

  // === Paging: through the URL (overrides of BaseListPagedComponent) ===

  override goToPage(page: number): void {
    if (page < 1 || (this.totalPages && page > this.totalPages)) return;
    this.updateUrl({ page });
  }

  override changePageSize(size: number): void {
    this.updateUrl({ pageSize: size, page: 1 });
  }

  // === Filters and sorting: every one of them only changes the URL ===

  clearSearch(): void {
    this.searchControl.setValue('', { emitEvent: false });
    this.updateUrl({ q: '', page: 1 });
  }

  onAlertLevelChange(alertLevel: ExpiryAlertLevel | null): void {
    this.updateUrl({ alertLevel, page: 1 });
  }

  onIncludeZeroChange(includeZeroQuantity: boolean): void {
    this.updateUrl({ includeZeroQuantity, page: 1 });
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.updateUrl({ pharmacyId, page: 1 });
  }

  /** (matSortChange) of the table: the column id becomes the backend's sort column (SORT_COLUMNS). */
  onSortChange(sort: Sort): void {
    this.updateUrl({
      sortBy: SORT_COLUMNS[sort.active] ?? 'ExpiryDate',
      sortDescending: sort.direction === 'desc',
      page: 1,
    });
  }

  /** Button in the "no results" empty state: removes every filter (keeps the sorting and the page size). */
  clearFilters(): void {
    this.searchControl.setValue('', { emitEvent: false });
    this.expiryToControl.setValue(null, { emitEvent: false });
    this.updateUrl({
      q: '',
      expiryTo: null,
      alertLevel: null,
      includeZeroQuantity: false,
      pharmacyId: null,
      page: 1,
    });
  }

  /** Label of a level option with its day range from Settings, e.g. "Drugi prag (1–30 dana)". */
  levelOptionParams(): Record<string, number> {
    return {
      first: this.settings?.expiryAlertFirstThresholdDays ?? 0,
      second: this.settings?.expiryAlertSecondThresholdDays ?? 0,
      afterSecond: (this.settings?.expiryAlertSecondThresholdDays ?? 0) + 1,
    };
  }

  // === Row action: shelf location (manager or pharmacist) ===

  /**
   * Opens the shelf location dialog. On save the dialog closes with true; the list is reloaded so the row shows the
   * stored (trimmed) value. Later issues add their actions to the same row menu: request transfer (#18, manager, below)
   * and propose write-off (#20).
   */
  onEditShelfLocation(row: ListStockQueryDto): void {
    this.dialog
      .open<ShelfLocationDialogComponent, ShelfLocationDialogData, boolean>(ShelfLocationDialogComponent, {
        width: '480px',
        data: {
          stockItemId: row.id,
          medication: `${row.medicationName} ${row.medicationStrength}`,
          lotNumber: row.lotNumber,
          shelfLocation: row.shelfLocation,
        },
      })
      .afterClosed()
      .subscribe((saved) => {
        if (saved) {
          this.toaster.success(this.translate.instant('STOCK.SHELF_DIALOG.SAVED', { lot: row.lotNumber }));
          this.loadPagedData();
        }
      });
  }

  // === Row action: request transfer (manager, #18) ===

  /**
   * Polica (#18): "Zatraži transfer" is offered while the batch can still be moved: packs on the shelf and NOT expired
   * (days left > 0). The stepper and the API check the same rules (plus the packs already promised to other transfers).
   */
  canRequestTransfer(row: ListStockQueryDto): boolean {
    return this.isManager() && row.quantity > 0 && row.daysLeft > 0;
  }

  /**
   * Polica (#20): a pharmacist or manager may propose a write-off of a batch that still has packs, expired or not
   * (expired batches are the main use case). The API checks the pharmacy and the available quantity again.
   */
  canProposeWriteOff(row: ListStockQueryDto): boolean {
    return this.isStaff() && row.quantity > 0;
  }

  /**
   * Polica (#20): opens the "Predloži otpis" dialog for this batch (issue #20: "Propose write-off from the stock
   * overview"). The dialog loads the batch and the reasons itself and shows its own snackbar; the stock does not
   * change until the manager approves, so the list is not reloaded.
   */
  onProposeWriteOff(row: ListStockQueryDto): void {
    this.dialog.open<WriteOffProposeDialogComponent, WriteOffProposeDialogData, boolean>(WriteOffProposeDialogComponent, {
      width: '560px',
      maxWidth: '95vw',
      data: { stockItemId: row.id },
    });
  }

  /** Polica (#18): opens the transfer stepper with this batch already chosen (?stockItemId=…). */
  onRequestTransfer(row: ListStockQueryDto): void {
    this.router.navigate(['/admin/transfers/new'], { queryParams: { stockItemId: row.id } });
  }

  // === Helpers ===

  /** The one way this list changes its state: same page, changed query parameters (merge keeps the others). */
  private updateUrl(change: Partial<StockUrlState>): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toStockQueryParams(change),
      queryParamsHandling: 'merge',
    });
  }

  /** Copies the URL state into the API request (ListStockRequest = the backend's ListStockQuery). */
  private applyStateToRequest(s: StockUrlState): void {
    this.request.search = s.q || null;
    this.request.expiryTo = s.expiryTo;
    this.request.alertLevel = s.alertLevel;
    this.request.includeZeroQuantity = s.includeZeroQuantity;
    // a non-admin never sends it (the backend would ignore it anyway)
    this.request.pharmacyId = this.isAdmin() ? s.pharmacyId : null;
    this.request.sortBy = s.sortBy;
    this.request.sortDescending = s.sortDescending;
    this.request.paging.page = s.page;
    this.request.paging.pageSize = s.pageSize;
  }

  /** Filter options. If a request fails, errorLoggingInterceptor shows it and that filter just has fewer details. */
  private loadFilterOptions(): void {
    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    // GET /api/settings works for every role (#11)
    this.settingsApi
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((settings) => (this.settings = settings));
  }
}
