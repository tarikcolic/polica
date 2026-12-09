import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslateService } from '@ngx-translate/core';
import { debounceTime, map, Subject, Subscription } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { ListLowStockQueryDto, ListLowStockRequest } from '../../../../api-services/stock/stock-api.model';
import { StockApiService } from '../../../../api-services/stock/stock-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';

const SEARCH_DEBOUNCE_MS = 400;

/**
 * Polica (#14): the "Niska zaliha" tab of /admin/stock: medications whose usable (non-expired, not recalled) quantity in
 * a pharmacy is below their MinStockLevel from the catalog (#10), the biggest shortage first. It answers "what should
 * be ordered?" (purchase orders, #12).
 *
 * A simpler list than the batch tab: its few filters (search, pharmacy for the administrator) live in the component,
 * not in the URL, the same way as the code list pages (#6). Only the batch tab, the main list, keeps its state in the
 * URL. The tab is created only when it is opened (matTabContent in stock-overview.component.html), so the request
 * runs only for users who look at it.
 */
@Component({
  selector: 'app-low-stock',
  standalone: false,
  templateUrl: './low-stock.component.html',
  styleUrl: './low-stock.component.scss',
})
export class LowStockComponent extends BaseListPagedComponent<ListLowStockQueryDto, ListLowStockRequest> implements OnInit {
  private readonly api = inject(StockApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  readonly isAdmin = inject(CurrentUserService).isAdmin;

  /** Pharmacy filter options (administrator only). */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** Text in the search box; request.search gets it only after a pause in typing. */
  searchText = '';

  hasLoaded = false;

  private readonly searchChanges = new Subject<string>();
  private loadSubscription?: Subscription;

  constructor() {
    super();
    this.request = new ListLowStockRequest();
  }

  /** The pharmacy column only for the administrator: without a filter one row is one (pharmacy, medication) pair. */
  get displayedColumns(): string[] {
    const columns = ['medication', 'atcCode', 'availableQuantity', 'minStockLevel', 'shortage'];
    return this.isAdmin() ? ['pharmacy', ...columns] : columns;
  }

  get hasFilters(): boolean {
    return !!this.request.search || this.request.pharmacyId != null;
  }

  ngOnInit(): void {
    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    this.searchChanges
      .pipe(
        map((text) => text.trim()),
        debounceTime(SEARCH_DEBOUNCE_MS),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((search) => {
        this.request.search = search || null;
        this.reloadFromFirstPage();
      });

    this.initList(); // → loadData() → loadPagedData()
  }

  protected loadPagedData(): void {
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .lowStock(this.request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          this.stopLoading();
          this.hasLoaded = true;
          this.handlePageResult(page);
        },
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  retry(): void {
    this.loadPagedData();
  }

  onSearchInput(text: string): void {
    this.searchText = text;
    this.searchChanges.next(text);
  }

  clearSearch(): void {
    this.searchText = '';
    this.request.search = null;
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  clearFilters(): void {
    this.searchText = '';
    this.request.search = null;
    this.request.pharmacyId = null;
    this.reloadFromFirstPage();
  }

  /** A filter changed: the old page number may not exist any more, so start from page 1. */
  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}
