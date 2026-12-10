import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Subscription } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import {
  ListPurchaseOrdersQueryDto,
  ListPurchaseOrdersRequest,
  PurchaseOrderStatus,
} from '../../../../api-services/purchase-orders/purchase-orders-api.model';
import { PurchaseOrdersApiService } from '../../../../api-services/purchase-orders/purchase-orders-api.service';
import { SupplierLookupQueryDto } from '../../../../api-services/suppliers/suppliers-api.model';
import { SuppliersApiService } from '../../../../api-services/suppliers/suppliers-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { toDateOnly } from '../../../../core/forms/date-only';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { PURCHASE_ORDER_STATUSES, statusLook } from '../purchase-order-status';

/**
 * Polica (#12): /admin/purchase-orders, the list of purchase orders.
 *   manager       → the orders of their own pharmacy, with "Nova narudžba";
 *   administrator → the whole chain, read-only, with an extra pharmacy filter and column.
 * The backend enforces the same scoping (ListPurchaseOrdersQueryHandler); the UI only adapts what it shows.
 *
 * The same structure as SuppliersComponent (#9):
 *   BaseComponent → BaseListComponent → BaseListPagedComponent (request.paging, goToPage(), changePageSize())
 *    └ PurchaseOrdersComponent (this class): filters and loading a page
 * A click on a row opens the detail page (/admin/purchase-orders/{id}), where the status actions are.
 */
@Component({
  selector: 'app-purchase-orders',
  standalone: false,
  templateUrl: './purchase-orders.component.html',
  styleUrl: './purchase-orders.component.scss',
})
export class PurchaseOrdersComponent
  extends BaseListPagedComponent<ListPurchaseOrdersQueryDto, ListPurchaseOrdersRequest>
  implements OnInit
{
  private readonly api = inject(PurchaseOrdersApiService);
  private readonly suppliersApi = inject(SuppliersApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  /**
   * Polica (#21): the extra option of the status filter, "Otvorene" (Sent + PartiallyReceived). It is not one status,
   * so the select uses this word as its value and the request gets open=true instead of a status.
   */
  protected readonly OPEN = 'open' as const;
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Signals from the decoded JWT; they only choose what the page shows. */
  private readonly currentUser = inject(CurrentUserService);
  readonly isAdmin = this.currentUser.isAdmin;
  readonly isManager = this.currentUser.isManager;

  /** Used by the template: badge look of a status, and the options of the status filter. */
  protected readonly statusLook = statusLook;
  protected readonly statuses = PURCHASE_ORDER_STATUSES;
  /** The enum itself, so the template can write Status.Cancelled instead of the number 5. */
  protected readonly Status = PurchaseOrderStatus;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;

  /** Filter options: active suppliers (the same lookup as the form) and, for the administrator, active pharmacies. */
  suppliers: SupplierLookupQueryDto[] = [];
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** The two date filters (creation day from / to). Each change reloads page 1 (see ngOnInit). */
  readonly createdFrom = new FormControl<Date | null>(null);
  readonly createdTo = new FormControl<Date | null>(null);

  /** false until the first page arrives: the template shows the table skeleton instead of an empty table. */
  hasLoaded = false;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    // BaseListPagedComponent reads paging from this.request (page 1, 10 rows); no filters = all orders
    this.request = new ListPurchaseOrdersRequest();
  }

  /** Column order of the mat-table; the pharmacy column only for the administrator (a manager has one pharmacy). */
  get displayedColumns(): string[] {
    const columns = ['number', 'supplier', 'status', 'createdAt', 'expectedAt', 'itemCount', 'actions'];
    return this.isAdmin() ? ['number', 'pharmacy', ...columns.slice(1)] : columns;
  }

  /** true when any filter is set; the empty state then offers "clear filters" instead of "new order". */
  get hasFilters(): boolean {
    const r = this.request;
    return r.status != null || r.open === true || r.supplierId != null || r.pharmacyId != null || !!r.createdFrom || !!r.createdTo;
  }

  ngOnInit(): void {
    // Polica (#21): a link from the dashboard opens the list already filtered: ?open=true ("Otvorene narudžbe") or
    // ?status=2. Read once, before the first load; later changes of the filter are not written back to the URL.
    const params = this.route.snapshot.queryParamMap;
    if (params.get('open') === 'true') {
      this.request.open = true;
    } else {
      const status = Number(params.get('status'));
      if (this.statuses.includes(status as PurchaseOrderStatus)) {
        this.request.status = status as PurchaseOrderStatus;
      }
    }
    // Filter options. If a lookup fails, errorLoggingInterceptor shows it and that filter just has no options.
    this.suppliersApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.suppliers = items));

    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    // A picked (or cleared) day → "yyyy-MM-dd" in the request → page 1. Text that is not a date gives null.
    this.createdFrom.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((date) => {
      this.request.createdFrom = toDateOnly(date);
      this.reloadFromFirstPage();
    });
    this.createdTo.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((date) => {
      this.request.createdTo = toDateOnly(date);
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

  /** A status, "Otvorene" (open: several statuses, #21) or null = all. */
  onStatusChange(status: PurchaseOrderStatus | 'open' | null): void {
    this.request.open = status === this.OPEN ? true : null;
    this.request.status = status === this.OPEN ? null : status;
    this.reloadFromFirstPage();
  }

  onSupplierChange(supplierId: number | null): void {
    this.request.supplierId = supplierId;
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  /** Button in the "no results" empty state: removes every filter at once (one load, not one per filter). */
  clearFilters(): void {
    // emitEvent: false → the two valueChanges subscriptions above do not each start a load
    this.createdFrom.setValue(null, { emitEvent: false });
    this.createdTo.setValue(null, { emitEvent: false });
    this.request.status = null;
    this.request.open = null;
    this.request.supplierId = null;
    this.request.pharmacyId = null;
    this.request.createdFrom = null;
    this.request.createdTo = null;
    this.reloadFromFirstPage();
  }

  /** A click on a row opens its detail page. */
  openOrder(order: ListPurchaseOrdersQueryDto): void {
    this.router.navigate(['/admin/purchase-orders', order.id]);
  }

  /** A changed filter starts on the first page (page 3 of the old result may not exist in the new one). */
  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}
