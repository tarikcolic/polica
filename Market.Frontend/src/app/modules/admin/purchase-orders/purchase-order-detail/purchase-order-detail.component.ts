import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Observable } from 'rxjs';
import {
  GetPurchaseOrderByIdQueryDto,
  PurchaseOrderStatus,
} from '../../../../api-services/purchase-orders/purchase-orders-api.model';
import { PurchaseOrdersApiService } from '../../../../api-services/purchase-orders/purchase-orders-api.service';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { DialogHelperService } from '../../../shared/services/dialog-helper.service';
import { statusLook } from '../purchase-order-status';

/** The two status actions of this page; also the middle part of their translation keys (PURCHASE_ORDERS.SEND.*). */
type OrderAction = 'SEND' | 'CANCEL';

/**
 * Polica (#12): /admin/purchase-orders/{id}, the read-only view of one order (header + lines) with its actions.
 * Issue #12: "read-only view outside Draft"; a draft is edited on the separate edit page.
 *
 * The buttons only appear when the action is allowed, following the backend's rules (PurchaseOrderEntity):
 *   Edit   → Draft
 *   Send   → Draft                      (confirm modal, then POST .../send)
 *   Cancel → Draft, or Sent             (confirm modal with a red button, then POST .../cancel)
 * and only for a manager (the administrator reads the whole chain but changes nothing). Hiding a button is only
 * comfort: the API checks the same rules and answers 403 / 409, which this page shows as a snackbar.
 * Polica (#13): "Zaprimi robu" → the goods receipt page, for a manager or pharmacist, while the order is Sent or
 * PartiallyReceived; the lines show what is still to come, and a second table lists the receipts.
 */
@Component({
  selector: 'app-purchase-order-detail',
  standalone: false,
  templateUrl: './purchase-order-detail.component.html',
  styleUrl: './purchase-order-detail.component.scss',
})
export class PurchaseOrderDetailComponent extends BaseComponent implements OnInit {
  private readonly api = inject(PurchaseOrdersApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialogHelper = inject(DialogHelperService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** From the decoded JWT; only a manager sees the status buttons, a manager or pharmacist the receive button. */
  private readonly currentUser = inject(CurrentUserService);
  readonly isManager = this.currentUser.isManager;
  readonly isPharmacist = this.currentUser.isEmployee;

  protected readonly statusLook = statusLook;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;

  /** Columns of the lines table. */
  readonly displayedColumns = ['medication', 'atcCode', 'orderedQuantity', 'receivedQuantity', 'remainingQuantity'];

  /** Polica (#13): columns of the receipts table. */
  readonly receiptColumns = ['receivedAt', 'deliveryNote', 'medication', 'lot', 'expiryDate', 'quantity', 'unitCost', 'receivedBy'];

  orderId!: number;

  /** The order as the server sent it last; null until the first load. */
  order: GetPurchaseOrderByIdQueryDto | null = null;

  /** true while send/cancel runs: the buttons are disabled, so a double click cannot send twice. */
  isWorking = false;

  /** Draft → the manager may edit and send. */
  get canEdit(): boolean {
    return this.isManager() && this.order?.status === PurchaseOrderStatus.Draft;
  }

  /**
   * Draft, or Sent → the manager may cancel. (Sent with goods already received cannot happen: the first receipt moves
   * the order to PartiallyReceived. The backend checks it anyway.)
   */
  get canCancel(): boolean {
    const status = this.order?.status;
    return this.isManager() && (status === PurchaseOrderStatus.Draft || status === PurchaseOrderStatus.Sent);
  }

  /**
   * Polica (#13): Sent or PartiallyReceived → a manager or pharmacist of the pharmacy may receive goods (the API
   * also checks that it is their own pharmacy).
   */
  get canReceive(): boolean {
    const status = this.order?.status;
    return (
      (this.isManager() || this.isPharmacist()) &&
      (status === PurchaseOrderStatus.Sent || status === PurchaseOrderStatus.PartiallyReceived)
    );
  }

  /** Polica (#13): total packs still to come, for the summary under the lines. */
  get totalRemaining(): number {
    return this.order?.items.reduce((sum, item) => sum + item.orderedQuantity - item.receivedQuantity, 0) ?? 0;
  }

  /** Total ordered packs over all lines, for the summary under the table. */
  get totalOrdered(): number {
    return this.order?.items.reduce((sum, item) => sum + item.orderedQuantity, 0) ?? 0;
  }

  ngOnInit(): void {
    this.orderId = Number(this.route.snapshot.paramMap.get('id'));
    this.loadOrder();
  }

  loadOrder(): void {
    this.startLoading();

    this.api
      .getById(this.orderId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (order) => {
          this.order = order;
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          // 404 (wrong id) or 403 (another pharmacy's order): say why and go back to the list.
          // 403 already got its snackbar from errorLoggingInterceptor.
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.router.navigate(['/admin/purchase-orders']);
        },
      });
  }

  /** "Pošalji dobavljaču": confirm modal, then Draft → Sent. */
  onSend(): void {
    this.runAction('SEND', 'primary', () => this.api.send(this.orderId));
  }

  /** "Otkaži narudžbu": confirm modal with a red button, then → Cancelled. */
  onCancelOrder(): void {
    this.runAction('CANCEL', 'warn', () => this.api.cancel(this.orderId));
  }

  /**
   * Shared flow of both actions: confirm modal (the shared one from #5, with the order number in the text) → API call
   * → success snackbar and reload (the status, OrderedAt and the buttons change). On an error (e.g. 409 "the expected
   * date has passed", "the supplier was deactivated") the server's message is shown and the order reloaded, so the
   * page shows the current state.
   */
  private runAction(action: OrderAction, color: 'primary' | 'warn', call: () => Observable<void>): void {
    const order = this.order;
    if (!order || this.isWorking) {
      return;
    }

    const keys = `PURCHASE_ORDERS.${action}`;
    const params = { number: order.number, supplier: order.supplierName };

    this.dialogHelper
      .confirmAction(`${keys}.TITLE`, `${keys}.MESSAGE`, `${keys}.CONFIRM`, params, color)
      .subscribe((confirmed) => {
        if (!confirmed) {
          return;
        }

        this.isWorking = true;
        call()
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: () => {
              this.isWorking = false;
              this.toaster.success(this.translate.instant(`${keys}.SUCCESS`, params));
              this.loadOrder();
            },
            error: (err: HttpErrorResponse) => {
              this.isWorking = false;
              if (err.status !== 403) {
                this.toaster.error(getErrorMessage(err, this.translate));
              }
              this.loadOrder();
            },
          });
      });
  }
}
