import { Component, computed, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl } from '@angular/forms';
import { Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Subscription } from 'rxjs';
import {
  DispenseType,
  ListDispensesQueryDto,
  ListDispensesRequest,
} from '../../../../api-services/dispenses/dispenses-api.model';
import { DispensesApiService } from '../../../../api-services/dispenses/dispenses-api.service';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { toDateOnly } from '../../../../core/forms/date-only';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { DISPENSE_TYPES, dispenseTypeLook } from '../dispense-type';

/**
 * Polica (#15): /admin/dispenses, the dispense history (issue #15: "dispense history list", "paged history with date
 * range").
 *   manager or pharmacist → the dispenses of their own pharmacy, with "Novo izdavanje";
 *   administrator         → the whole chain, read-only, with an extra pharmacy filter and column.
 * The backend enforces the same scoping (ListDispensesQueryHandler); the UI only adapts what it shows.
 *
 * The same structure as the purchase order list (#12):
 *   BaseComponent → BaseListComponent → BaseListPagedComponent (request.paging, goToPage(), changePageSize())
 *    └ DispensesComponent (this class): filters (type, pharmacy, date range) and loading a page
 * A click on a row opens the detail page (/admin/dispenses/{id}) with the lots that were used.
 */
@Component({
  selector: 'app-dispenses',
  standalone: false,
  templateUrl: './dispenses.component.html',
  styleUrl: './dispenses.component.scss',
})
export class DispensesComponent
  extends BaseListPagedComponent<ListDispensesQueryDto, ListDispensesRequest>
  implements OnInit
{
  private readonly api = inject(DispensesApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly router = inject(Router);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Signals from the decoded JWT; they only choose what the page shows. */
  private readonly currentUser = inject(CurrentUserService);
  readonly isAdmin = this.currentUser.isAdmin;
  /** A manager or pharmacist works in a pharmacy and may dispense (the API's "PharmacyStaff" policy). */
  readonly isStaff = computed(() => this.currentUser.isManager() || this.currentUser.isEmployee());

  /** Used by the template: badge look of a type, and the options of the type filter. */
  protected readonly typeLook = dispenseTypeLook;
  protected readonly types = DISPENSE_TYPES;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;

  /** Filter options for the administrator: the pharmacies of the chain. */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** The two date filters (dispensed from / to, inclusive). Each change reloads page 1 (see ngOnInit). */
  readonly dispensedFrom = new FormControl<Date | null>(null);
  readonly dispensedTo = new FormControl<Date | null>(null);

  /** false until the first page arrives: the template shows the table skeleton instead of an empty table. */
  hasLoaded = false;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    // BaseListPagedComponent reads paging from this.request (page 1, 10 rows); no filters = all dispenses
    this.request = new ListDispensesRequest();
  }

  /** Column order of the mat-table; the pharmacy column only for the administrator (staff have one pharmacy). */
  get displayedColumns(): string[] {
    const columns = ['number', 'dispensedAt', 'type', 'prescriptionNumber', 'pharmacist', 'medicationCount', 'totalQuantity', 'actions'];
    return this.isAdmin() ? ['number', 'pharmacy', ...columns.slice(1)] : columns;
  }

  /** true when any filter is set; the empty state then offers "clear filters" instead of "new dispense". */
  get hasFilters(): boolean {
    const r = this.request;
    return r.type != null || r.pharmacyId != null || !!r.dispensedFrom || !!r.dispensedTo;
  }

  ngOnInit(): void {
    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    // A picked (or cleared) day → "yyyy-MM-dd" in the request → page 1. Text that is not a date gives null.
    this.dispensedFrom.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((date) => {
      this.request.dispensedFrom = toDateOnly(date);
      this.reloadFromFirstPage();
    });
    this.dispensedTo.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((date) => {
      this.request.dispensedTo = toDateOnly(date);
      this.reloadFromFirstPage();
    });

    this.initList(); // → loadData() → loadPagedData()
  }

  protected loadPagedData(): void {
    // A newer load replaces one still running: unsubscribing cancels the older HTTP request, so an older response can
    // never overwrite the rows of a newer one.
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .list(this.request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          // stopLoading() first: handlePageResult() may start another load (the page no longer exists)
          this.stopLoading();
          this.hasLoaded = true;
          this.handlePageResult(page);
        },
        // the template shows the message with a "Pokušaj ponovo" button
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** "Pokušaj ponovo" after a failed load. */
  retry(): void {
    this.loadPagedData();
  }

  // === Filters: each one starts again on page 1 ===

  onTypeChange(type: DispenseType | null): void {
    this.request.type = type;
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  /** Button in the "no results" empty state: removes every filter at once (one load, not one per filter). */
  clearFilters(): void {
    // emitEvent: false → the two valueChanges subscriptions above do not each start a load
    this.dispensedFrom.setValue(null, { emitEvent: false });
    this.dispensedTo.setValue(null, { emitEvent: false });
    this.request.type = null;
    this.request.pharmacyId = null;
    this.request.dispensedFrom = null;
    this.request.dispensedTo = null;
    this.reloadFromFirstPage();
  }

  /** A click on a row opens its detail page. */
  openDispense(row: ListDispensesQueryDto): void {
    this.router.navigate(['/admin/dispenses', row.id]);
  }

  /** A changed filter starts on the first page (page 3 of the old result may not exist in the new one). */
  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}
