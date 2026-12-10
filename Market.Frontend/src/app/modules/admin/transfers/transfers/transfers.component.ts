import { Component, computed, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Observable, Subscription } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import {
  ListStockTransfersQueryDto,
  ListStockTransfersRequest,
  StockTransferStatus,
  TransferDirection,
} from '../../../../api-services/transfers/transfers-api.model';
import { TransfersApiService } from '../../../../api-services/transfers/transfers-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { DialogHelperService } from '../../../shared/services/dialog-helper.service';
import { TransferRejectDialogComponent } from '../transfer-reject-dialog/transfer-reject-dialog.component';
import { TRANSFER_STATUSES, transferStatusLook } from '../transfer-status';

/** The URL word of the incoming tab (?tab=incoming); the outgoing tab is the default and has no parameter. */
const INCOMING_TAB = 'incoming';

/**
 * Polica (#18, #19): /admin/transfers, the transfers screen (issue #18: "Transfers screen with Outgoing / Incoming tabs,
 * status badges, actions per status and role"; issue #19: "Ship and Receive actions on the transfers screen, confirm
 * modal on both; in-transit shipments visible on the destination's incoming tab").
 *
 *   manager or pharmacist → two tabs for their own pharmacy:
 *       "Odlazni" (outgoing): transfers of OUR batches to other pharmacies → the manager may CANCEL (Requested/Approved);
 *         the manager OR pharmacist SHIPS an approved one (#19).
 *       "Dolazni" (incoming): transfers TO our pharmacy → the manager may APPROVE or REJECT (Requested); the manager OR
 *         pharmacist RECEIVES a shipped one (#19). Shipped rows are "in transit": highlighted, with a hint.
 *   administrator → one list of the whole chain with "from" and "to" columns and a pharmacy filter, read-only.
 *
 * Which buttons a row shows follows the backend's rules (StockTransferEntity and the handlers): the tab says which side
 * our pharmacy is on (the list of a tab contains only that side), the status says what is still allowed. Hiding a
 * button is only comfort: the API checks the same rules and answers 403 / 409, which this page shows as a snackbar.
 * The open tab is in the URL (?tab=incoming), so a link can open the incoming tab directly.
 * Built like the other lists: BaseComponent → BaseListComponent → BaseListPagedComponent (paging) → this class.
 */
@Component({
  selector: 'app-transfers',
  standalone: false,
  templateUrl: './transfers.component.html',
  styleUrl: './transfers.component.scss',
})
export class TransfersComponent
  extends BaseListPagedComponent<ListStockTransfersQueryDto, ListStockTransfersRequest>
  implements OnInit
{
  private readonly api = inject(TransfersApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly dialog = inject(MatDialog);
  private readonly dialogHelper = inject(DialogHelperService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Signals from the decoded JWT; they only choose what the page shows (the API checks the roles again). */
  private readonly currentUser = inject(CurrentUserService);
  readonly isAdmin = this.currentUser.isAdmin;
  readonly isManager = this.currentUser.isManager;
  /** Manager or pharmacist: works in a pharmacy, so sees the two tabs of that pharmacy. */
  readonly isStaff = computed(() => this.currentUser.isManager() || this.currentUser.isEmployee());

  protected readonly statuses = TRANSFER_STATUSES;
  protected readonly statusLook = transferStatusLook;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;
  protected readonly Status = StockTransferStatus;
  protected readonly Direction = TransferDirection;

  /**
   * Polica (#21): the extra option of the status filter, "U toku" (Requested + Approved + Shipped). Not one status, so
   * the select uses this word and the request gets inProgress=true instead of a status.
   */
  protected readonly IN_PROGRESS = 'inProgress' as const;

  /** Pharmacy filter options (administrator only). */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** The open tab (staff only); read from the URL. */
  direction = TransferDirection.Outgoing;

  /** false until the first page of the current tab arrives: the template shows the skeleton instead of an empty table. */
  hasLoaded = false;

  /** Id of the transfer being approved / cancelled / shipped / received (buttons disabled meanwhile); null = none. */
  workingId: number | null = null;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    this.request = new ListStockTransfersRequest();
  }

  /**
   * Column order. The administrator sees both pharmacies (whole chain); staff see only the OTHER pharmacy of the open
   * tab (the destination on "Odlazni", the source on "Dolazni"), because their own is the same on every row.
   * The action column for a manager or pharmacist (since #19 the pharmacist ships and receives); the administrator
   * only reads.
   */
  get displayedColumns(): string[] {
    const columns = ['id', 'medication', 'expiryDate', 'quantity'];
    if (this.isAdmin()) {
      columns.push('from', 'to');
    } else {
      columns.push(this.direction === TransferDirection.Outgoing ? 'to' : 'from');
    }
    columns.push('reason', 'requested', 'status');
    if (this.isStaff()) {
      columns.push('actions');
    }
    return columns;
  }

  /** true when a filter is set; the empty state then offers "clear filters". */
  get hasFilters(): boolean {
    return this.request.status != null || this.request.inProgress === true || this.request.pharmacyId != null;
  }

  ngOnInit(): void {
    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    // Polica (#21): a link from the dashboard opens the list already filtered: ?status=1 (with ?tab=incoming: "waiting
    // for my approval") or ?inProgress=true. Read once; later filter changes are not written back to the URL.
    const params = this.route.snapshot.queryParamMap;
    if (params.get('inProgress') === 'true') {
      this.request.inProgress = true;
    } else {
      const status = Number(params.get('status'));
      if (this.statuses.includes(status as StockTransferStatus)) {
        this.request.status = status as StockTransferStatus;
      }
    }

    // URL → tab → load. Emits once right away (the first load), then on every tab change (our own onTabChange, a link,
    // Back/Forward). The administrator has no tabs: no direction, the whole chain (or the chosen pharmacy).
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.direction = params.get('tab') === INCOMING_TAB ? TransferDirection.Incoming : TransferDirection.Outgoing;
      this.request.direction = this.isAdmin() ? null : this.direction;
      this.request.paging.page = 1;
      this.hasLoaded = false; // another tab: show the skeleton, not the previous tab's rows
      this.loadPagedData();
    });
  }

  protected loadPagedData(): void {
    // A newer load cancels an older one still running, so an older response never replaces newer rows.
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .list(this.request)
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

  // === Tabs and filters ===

  /** A click on a tab → URL (merge keeps any other parameter); the URL subscription above loads the list. */
  onTabChange(direction: TransferDirection): void {
    if (direction === this.direction) {
      return;
    }
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { tab: direction === TransferDirection.Incoming ? INCOMING_TAB : null },
      queryParamsHandling: 'merge',
    });
  }

  /** A status, "U toku" (in progress: several statuses, #21) or null = all. */
  onStatusChange(status: StockTransferStatus | 'inProgress' | null): void {
    this.request.inProgress = status === this.IN_PROGRESS ? true : null;
    this.request.status = status === this.IN_PROGRESS ? null : status;
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  clearFilters(): void {
    this.request.status = null;
    this.request.inProgress = null;
    this.request.pharmacyId = null;
    this.reloadFromFirstPage();
  }

  // === Which actions a row offers (the same rules as StockTransferEntity; the API decides in the end) ===

  /**
   * Approve / Reject: the manager of the DESTINATION, while the transfer waits for a decision. On the incoming tab every
   * row's destination is the manager's own pharmacy (the API returns only those), so the tab is enough to know it.
   */
  canDecide(row: ListStockTransfersQueryDto): boolean {
    return (
      this.isManager() && this.direction === TransferDirection.Incoming && row.status === StockTransferStatus.Requested
    );
  }

  /** Cancel: the manager of the SOURCE (outgoing tab), before shipping (Requested or Approved). */
  canCancel(row: ListStockTransfersQueryDto): boolean {
    return (
      this.isManager() &&
      this.direction === TransferDirection.Outgoing &&
      (row.status === StockTransferStatus.Requested || row.status === StockTransferStatus.Approved)
    );
  }

  /**
   * Polica (#19) Ship: a manager OR pharmacist of the SOURCE (outgoing tab), once the destination has approved it. The
   * API also re-checks that the packs are still on the shelf (409 with the number left when some were dispensed).
   */
  canShip(row: ListStockTransfersQueryDto): boolean {
    return this.isStaff() && this.direction === TransferDirection.Outgoing && row.status === StockTransferStatus.Approved;
  }

  /**
   * Polica (#19) Receive: a manager OR pharmacist of the DESTINATION (incoming tab), while the packs are in transit
   * (Shipped). The same condition marks the row as "in transit to us" (highlight and hint).
   */
  canReceive(row: ListStockTransfersQueryDto): boolean {
    return this.isStaff() && this.direction === TransferDirection.Incoming && row.status === StockTransferStatus.Shipped;
  }

  /** The row waits for something OUR pharmacy does (decide, ship or receive): it gets the coloured left edge. */
  needsOurAction(row: ListStockTransfersQueryDto): boolean {
    return this.canDecide(row) || this.canShip(row) || this.canReceive(row);
  }

  /** A transfer that ended without moving anything (rejected, cancelled) is history: the row is greyed out. */
  isClosedWithoutTransfer(row: ListStockTransfersQueryDto): boolean {
    return row.status === StockTransferStatus.Rejected || row.status === StockTransferStatus.Cancelled;
  }

  // === Actions ===

  /** "Odobri": the shared confirm modal (#5), then POST …/approve. */
  onApprove(row: ListStockTransfersQueryDto): void {
    this.runConfirmedAction(row, 'APPROVE', 'primary', () => this.api.approve(row.id));
  }

  /** "Otkaži": the shared confirm modal with a red button, then POST …/cancel. */
  onCancelTransfer(row: ListStockTransfersQueryDto): void {
    this.runConfirmedAction(row, 'CANCEL', 'warn', () => this.api.cancel(row.id));
  }

  /**
   * Polica (#19) "Otpremi": the confirm modal says that the packs leave our stock at once and the transfer can no
   * longer be cancelled; then POST …/ship.
   */
  onShip(row: ListStockTransfersQueryDto): void {
    this.runConfirmedAction(row, 'SHIP', 'primary', () => this.api.ship(row.id));
  }

  /** Polica (#19) "Zaprimi": the confirm modal (the packs are added to our stock), then POST …/receive. */
  onReceive(row: ListStockTransfersQueryDto): void {
    this.runConfirmedAction(row, 'RECEIVE', 'primary', () => this.api.receive(row.id));
  }

  /**
   * "Odbij": the reject dialog asks for the required note and sends the request itself; it closes with true when the
   * transfer was rejected, and the list then shows the snackbar and reloads.
   */
  onReject(row: ListStockTransfersQueryDto): void {
    this.dialog
      .open<TransferRejectDialogComponent, ListStockTransfersQueryDto, boolean>(TransferRejectDialogComponent, {
        width: '560px',
        maxWidth: '95vw',
        data: row,
      })
      .afterClosed()
      .subscribe((rejected) => {
        if (rejected) {
          this.toaster.success(this.translate.instant('TRANSFERS.REJECT.SUCCESS', this.actionParams(row)));
          this.loadPagedData();
        }
      });
  }

  /**
   * Shared flow of approve, cancel, ship and receive (like the purchase order detail, #12): confirm modal with the
   * transfer in the text → API call → success snackbar and reload. On an error (e.g. 409 "the source cancelled it
   * meanwhile", "the batch has expired" or "only 5 packs are left on the shelf") the server's message is shown and the
   * list reloaded, so the row shows the current state.
   */
  private runConfirmedAction(
    row: ListStockTransfersQueryDto,
    action: 'APPROVE' | 'CANCEL' | 'SHIP' | 'RECEIVE',
    color: 'primary' | 'warn',
    call: () => Observable<void>
  ): void {
    if (this.workingId !== null) {
      return;
    }

    const keys = `TRANSFERS.${action}`;
    const params = this.actionParams(row);

    this.dialogHelper
      .confirmAction(`${keys}.TITLE`, `${keys}.MESSAGE`, `${keys}.CONFIRM`, params, color)
      .subscribe((confirmed) => {
        if (!confirmed) {
          return;
        }

        this.workingId = row.id;
        call()
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: () => {
              this.workingId = null;
              this.toaster.success(this.translate.instant(`${keys}.SUCCESS`, params));
              this.loadPagedData();
            },
            error: (err: HttpErrorResponse) => {
              this.workingId = null;
              // 403 already got its snackbar from errorLoggingInterceptor
              if (err.status !== 403) {
                this.toaster.error(getErrorMessage(err, this.translate));
              }
              this.loadPagedData();
            },
          });
      });
  }

  /** Values for the {{placeholders}} of the confirm texts and snackbars. */
  private actionParams(row: ListStockTransfersQueryDto): Record<string, unknown> {
    return {
      id: row.id,
      quantity: row.quantity,
      medication: `${row.medicationName} ${row.medicationStrength}`,
      lot: row.lotNumber,
      from: row.fromPharmacyName,
      to: row.toPharmacyName,
    };
  }

  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}
