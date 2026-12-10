import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Params } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { GetPharmacyDashboardQueryDto } from '../../../../api-services/dashboard/dashboard-api.model';
import { DashboardApiService } from '../../../../api-services/dashboard/dashboard-api.service';
import { StockTransferStatus } from '../../../../api-services/transfers/transfers-api.model';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';

/** One line of the to-do panel: what, how many, and the list where it is done. */
interface ToDoItem {
  icon: string;
  labelKey: string;
  count: number;
  link: string;
  queryParams?: Params;
}

/**
 * Polica (#21): the pharmacy manager's dashboard on /admin (issue #21, "Manager (own pharmacy)"):
 *   the same figure cards as the chain dashboard, scoped to this pharmacy (the API reads the pharmacy itself),
 *   the to-do panel: write-offs and incoming transfers waiting for MY approval, shipments on their way to us, orders
 *     waiting for the goods; each line links to the filtered list where the work is done,
 *   the medications below their minimum (the low stock rule of #14): the count and the five biggest shortages.
 * One request (GET /api/dashboard/pharmacy). Skeletons while loading, a retry banner on an error.
 */
@Component({
  selector: 'app-pharmacy-dashboard',
  standalone: false,
  templateUrl: './pharmacy-dashboard.component.html',
  styleUrl: './pharmacy-dashboard.component.scss',
})
export class PharmacyDashboardComponent extends BaseComponent implements OnInit {
  private readonly api = inject(DashboardApiService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  dashboard: GetPharmacyDashboardQueryDto | null = null;

  /** The to-do lines, built from the response (in the order of the issue). */
  toDo: ToDoItem[] = [];

  /** true when nothing is waiting: the panel shows "everything is done" instead of four zeros. */
  allDone = false;

  protected readonly lowStockColumns = ['medication', 'available', 'shortage'];

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.startLoading();
    this.api
      .pharmacy()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (dashboard) => {
          this.dashboard = dashboard;
          this.buildToDo(dashboard);
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** The four counts as lines with their links (the lists' URL filters: status, tab). */
  private buildToDo(dashboard: GetPharmacyDashboardQueryDto): void {
    const t = dashboard.toDo;
    this.toDo = [
      {
        icon: 'delete_sweep',
        labelKey: 'DASHBOARD.TODO.WRITE_OFFS',
        count: t.pendingWriteOffCount,
        // the write-off list shows the pending ones by default
        link: '/admin/write-offs',
      },
      {
        icon: 'thumb_up',
        labelKey: 'DASHBOARD.TODO.TRANSFERS_TO_APPROVE',
        count: t.transfersAwaitingApprovalCount,
        link: '/admin/transfers',
        queryParams: { tab: 'incoming', status: StockTransferStatus.Requested },
      },
      {
        icon: 'local_shipping',
        labelKey: 'DASHBOARD.TODO.INCOMING_SHIPMENTS',
        count: t.incomingShipmentCount,
        link: '/admin/transfers',
        queryParams: { tab: 'incoming', status: StockTransferStatus.Shipped },
      },
      {
        icon: 'inventory',
        labelKey: 'DASHBOARD.TODO.ORDERS_TO_RECEIVE',
        count: t.purchaseOrdersAwaitingReceiptCount,
        link: '/admin/purchase-orders',
        queryParams: { open: true },
      },
    ];
    this.allDone = this.toDo.every((x) => x.count === 0);
  }
}
