import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl } from '@angular/forms';
import { Sort } from '@angular/material/sort';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { debounceTime, map, Observable, Subscription } from 'rxjs';
import { DosageFormLookupQueryDto } from '../../../../api-services/dosage-forms/dosage-forms-api.model';
import { DosageFormsApiService } from '../../../../api-services/dosage-forms/dosage-forms-api.service';
import { ManufacturerLookupQueryDto } from '../../../../api-services/manufacturers/manufacturers-api.model';
import { ManufacturersApiService } from '../../../../api-services/manufacturers/manufacturers-api.service';
import {
  ListMedicationsQueryDto,
  ListMedicationsRequest,
} from '../../../../api-services/medications/medications-api.model';
import { MedicationsApiService } from '../../../../api-services/medications/medications-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { DialogHelperService } from '../../../shared/services/dialog-helper.service';
import { MedicationUrlState, readMedicationUrlState, toQueryParams } from '../medication-url-state';

/** Options of the three-state select filters ("all" = no filter). */
export type RxFilter = 'all' | 'rx' | 'otc';
export type StatusFilter = 'all' | 'active' | 'inactive';

/** Wait this long after the last key press before the search text goes into the URL (as the starter's search page). */
const SEARCH_DEBOUNCE_MS = 400;

/**
 * Polica (#10): /admin/medications, the medication catalog. Every role can search it; only the administrator sees
 * the add/edit/activate/deactivate buttons (and the API checks the role again).
 *
 * The difference from the other lists (#6-#9): the URL is the SOURCE OF TRUTH, following the starter's
 * search-products page. Data flows in one direction only:
 *
 *   user action (type, pick a filter, sort, page) ──► updateUrl()  ──► router changes the URL
 *                                                                        │
 *   loadPagedData() ◄── request built from the URL ◄── queryParamMap emits (also on refresh and Back/Forward)
 *
 * No control loads data by itself; it only changes the URL. That is why a refresh, a bookmark or the Back button
 * show exactly the same filters, sort and page: they all go through the same queryParamMap subscription.
 * goToPage() and changePageSize() of BaseListPagedComponent are overridden for the same reason (the starter's page
 * did not keep the page number in the URL; issue #10 requires it).
 */
@Component({
  selector: 'app-medications',
  standalone: false,
  templateUrl: './medications.component.html',
  styleUrl: './medications.component.scss',
})
export class MedicationsComponent
  extends BaseListPagedComponent<ListMedicationsQueryDto, ListMedicationsRequest>
  implements OnInit
{
  private readonly api = inject(MedicationsApiService);
  private readonly dosageFormsApi = inject(DosageFormsApiService);
  private readonly manufacturersApi = inject(ManufacturersApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialogHelper = inject(DialogHelperService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Signal from the decoded JWT: shows the admin-only buttons. Only UI; the API decides what is allowed. */
  readonly isAdmin = inject(CurrentUserService).isAdmin;

  /** The search box. It writes to the URL (debounced); the URL writes back to it with emitEvent: false. */
  readonly searchControl = new FormControl('', { nonNullable: true });

  /** Dropdown options of the filters (GET .../lookup of the #6 code lists). */
  dosageForms: DosageFormLookupQueryDto[] = [];
  manufacturers: ManufacturerLookupQueryDto[] = [];

  /** The state read from the URL last time (the selects and the sort headers show it). */
  state!: MedicationUrlState;

  /** false until the first page arrives: the template shows the table skeleton instead of an empty table. */
  hasLoaded = false;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    this.request = new ListMedicationsRequest();
  }

  /** The table columns; "actions" only for the administrator. */
  get displayedColumns(): string[] {
    const columns = ['name', 'atcCode', 'dosageForm', 'packSize', 'manufacturer', 'rx', 'status'];
    return this.isAdmin() ? [...columns, 'actions'] : columns;
  }

  /** Value of the "Režim izdavanja" select, derived from the URL state. */
  get rxFilter(): RxFilter {
    return this.state.prescriptionOnly === null ? 'all' : this.state.prescriptionOnly ? 'rx' : 'otc';
  }

  /** Value of the status select, derived from the URL state. */
  get statusFilter(): StatusFilter {
    return this.state.isActive === null ? 'all' : this.state.isActive ? 'active' : 'inactive';
  }

  /** true when any filter is set; the empty state then offers "clear filters" instead of "add". */
  get hasFilters(): boolean {
    const s = this.state;
    return !!s.q || s.dosageFormId != null || s.manufacturerId != null || s.prescriptionOnly != null || s.isActive != null;
  }

  ngOnInit(): void {
    this.loadFilterOptions();

    // 1) URL → state → request → load. Emits once right away (the URL the page was opened with), then on every
    //    change: our own updateUrl(), Back/Forward, a link. This is the ONLY place that loads the catalog.
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.state = readMedicationUrlState(params);
      this.applyStateToRequest(this.state);
      // emitEvent: false → does not trigger valueChanges below (no loop URL → search box → URL)
      this.searchControl.setValue(this.state.q, { emitEvent: false });
      this.loadPagedData();
    });

    // 2) typing → URL, after a pause; a new search starts on page 1. The debounce means one history entry per pause
    //    in typing (not per letter), so Back goes to the previous search, and from the first search back to the
    //    unfiltered catalog. (The starter's page used replaceUrl here, which made the state BEFORE the first search
    //    unreachable with Back.)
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
  }

  protected loadPagedData(): void {
    // A newer load replaces one still running (fast typing, quick paging): unsubscribing cancels the older HTTP
    // request, so an older response can never overwrite the rows of a newer one.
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
        // the template shows the message with a "Pokušaj ponovo" button
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** "Pokušaj ponovo" after a failed load (the URL did not change, so load directly). */
  retry(): void {
    this.loadPagedData();
  }

  // === Paging: through the URL (overrides of BaseListPagedComponent) ===

  /**
   * Called by the paginator bar (next/previous) and by handlePageResult() when the page in the URL no longer exists
   * (e.g. ?page=9 after a filter left 2 pages). Writes the page into the URL instead of loading directly.
   */
  override goToPage(page: number): void {
    if (page < 1 || (this.totalPages && page > this.totalPages)) return;
    this.updateUrl({ page });
  }

  /** Called by the paginator bar's page size select; a new page size starts on page 1. */
  override changePageSize(size: number): void {
    this.updateUrl({ pageSize: size, page: 1 });
  }

  // === Filters and sorting: every one of them only changes the URL ===

  clearSearch(): void {
    this.searchControl.setValue('', { emitEvent: false });
    this.updateUrl({ q: '', page: 1 });
  }

  onDosageFormChange(dosageFormId: number | null): void {
    this.updateUrl({ dosageFormId, page: 1 });
  }

  onManufacturerChange(manufacturerId: number | null): void {
    this.updateUrl({ manufacturerId, page: 1 });
  }

  onRxChange(value: RxFilter): void {
    this.updateUrl({ prescriptionOnly: value === 'all' ? null : value === 'rx', page: 1 });
  }

  onStatusChange(value: StatusFilter): void {
    this.updateUrl({ isActive: value === 'all' ? null : value === 'active', page: 1 });
  }

  /** (matSortChange) of the table: the column id "atcCode" sorts by ATC, anything else by name. */
  onSortChange(sort: Sort): void {
    this.updateUrl({
      sortBy: sort.active === 'atcCode' ? 'AtcCode' : 'Name',
      sortDescending: sort.direction === 'desc',
      page: 1,
    });
  }

  /** Button in the "no results" empty state: removes every filter (keeps the sorting and the page size). */
  clearFilters(): void {
    this.searchControl.setValue('', { emitEvent: false });
    this.updateUrl({
      q: '',
      dosageFormId: null,
      manufacturerId: null,
      prescriptionOnly: null,
      isActive: null,
      page: 1,
    });
  }

  // === Activate / deactivate (administrator) ===

  /** Confirm modal first (the shared modal from #5), then the API call; the URL stays the same, so reload directly. */
  onToggleActive(medication: ListMedicationsQueryDto): void {
    const deactivate = medication.isActive;
    const keys = deactivate ? 'MEDICATIONS.DEACTIVATE' : 'MEDICATIONS.ACTIVATE';
    const params = { name: `${medication.name} ${medication.strength}` };

    this.dialogHelper
      .confirmAction(`${keys}.TITLE`, `${keys}.MESSAGE`, `${keys}.CONFIRM`, params, deactivate ? 'warn' : 'primary')
      .subscribe((confirmed) => {
        if (!confirmed) {
          return;
        }

        const request$: Observable<void> = deactivate
          ? this.api.deactivate(medication.id)
          : this.api.activate(medication.id);

        request$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
          next: () => {
            this.toaster.success(this.translate.instant(`${keys}.SUCCESS`, params));
            this.loadPagedData();
          },
          error: (err: HttpErrorResponse) => {
            // 403 already got its snackbar from errorLoggingInterceptor
            if (err.status !== 403) {
              this.toaster.error(getErrorMessage(err, this.translate));
            }
            this.loadPagedData();
          },
        });
      });
  }

  // === Helpers ===

  /**
   * The one way this page changes its state: navigate to the same page with changed query parameters.
   * queryParamsHandling 'merge' keeps every parameter that is not in `change`; null removes one (toQueryParams).
   * Every change adds a browser history entry, so the Back button undoes the last search, filter, sort or page.
   */
  private updateUrl(change: Partial<MedicationUrlState>): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: toQueryParams(change),
      queryParamsHandling: 'merge',
    });
  }

  /** Copies the URL state into the API request (ListMedicationsRequest = the backend's ListMedicationsQuery). */
  private applyStateToRequest(s: MedicationUrlState): void {
    this.request.search = s.q || null;
    this.request.dosageFormId = s.dosageFormId;
    this.request.manufacturerId = s.manufacturerId;
    this.request.prescriptionOnly = s.prescriptionOnly;
    this.request.isActive = s.isActive;
    this.request.sortBy = s.sortBy;
    this.request.sortDescending = s.sortDescending;
    this.request.paging.page = s.page;
    this.request.paging.pageSize = s.pageSize;
  }

  /** Filter options. If a lookup fails, errorLoggingInterceptor shows it and that filter just has no options. */
  private loadFilterOptions(): void {
    this.dosageFormsApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.dosageForms = items));

    this.manufacturersApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.manufacturers = items));
  }
}
