import { CurrencyPipe } from '@angular/common';
import { Component, computed, DEFAULT_CURRENCY_CODE, DestroyRef, inject, LOCALE_ID, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatDialog } from '@angular/material/dialog';
import { TranslateService } from '@ngx-translate/core';
import { Subscription } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import {
  ListWriteOffsQueryDto,
  ListWriteOffsRequest,
  WriteOffStatus,
} from '../../../../api-services/write-offs/write-offs-api.model';
import { WriteOffsApiService } from '../../../../api-services/write-offs/write-offs-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { DialogHelperService } from '../../../shared/services/dialog-helper.service';
import { WriteOffRejectDialogComponent } from '../write-off-reject-dialog/write-off-reject-dialog.component';
import { WRITE_OFF_STATUSES, writeOffStatusLook } from '../write-off-status';

/**
 * Polica (#20): /admin/write-offs, the write-offs screen (issue #20: "paged list of pending write-offs for managers";
 * "approval modal showing quantity × unit cost = loss in KM").
 *
 *   manager    → the write-offs of their pharmacy, Pending first by default; APPROVE (confirm modal with the loss) or
 *                REJECT (dialog with a required note) a pending one.
 *   pharmacist → the same list, read-only: they see what they proposed and what the manager decided.
 *   administrator → the whole chain with a pharmacy filter, read-only.
 * Proposals are made from the stock overview and the alert list ("Predloži otpis" dialog), where the batch is chosen.
 *
 * Hiding the buttons is only comfort: the API answers 403 to a pharmacist and 409 to a decision that is no longer
 * possible, and this page shows the message and reloads.
 * Built like the transfer list (#18): BaseComponent → BaseListComponent → BaseListPagedComponent → this class.
 */
@Component({
  selector: 'app-write-offs',
  standalone: false,
  templateUrl: './write-offs.component.html',
  styleUrl: './write-offs.component.scss',
})
export class WriteOffsComponent extends BaseListPagedComponent<ListWriteOffsQueryDto, ListWriteOffsRequest> implements OnInit {
  private readonly api = inject(WriteOffsApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly dialog = inject(MatDialog);
  private readonly dialogHelper = inject(DialogHelperService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Formats KM amounts for the confirm modal's text the way the template's currency pipe does (bs-BA, "KM"). */
  private readonly currencyPipe = new CurrencyPipe(inject(LOCALE_ID), inject(DEFAULT_CURRENCY_CODE));

  /** Signals from the decoded JWT; they only choose what the page shows (the API checks the roles again). */
  private readonly currentUser = inject(CurrentUserService);
  readonly isAdmin = this.currentUser.isAdmin;
  readonly isManager = this.currentUser.isManager;
  /** Administrator or manager: may open the loss report. */
  readonly canSeeLosses = computed(() => this.currentUser.isAdmin() || this.currentUser.isManager());

  protected readonly statuses = WRITE_OFF_STATUSES;
  protected readonly statusLook = writeOffStatusLook;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;
  protected readonly Status = WriteOffStatus;

  /** Pharmacy filter options (administrator only). */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** false until the first page arrives: the template shows the skeleton instead of an empty table. */
  hasLoaded = false;

  /** Id of the write-off being approved (its buttons are disabled meanwhile); null = none. */
  workingId: number | null = null;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    this.request = new ListWriteOffsRequest();
    // Issue #20: the manager's list is about the PENDING proposals; the filter shows the decided ones on demand.
    this.request.status = WriteOffStatus.Pending;
  }

  /** Column order: the pharmacy only for the administrator; the action column only for a manager. */
  get displayedColumns(): string[] {
    const columns = ['id', 'medication', 'expiryDate', 'quantity'];
    if (this.isAdmin()) {
      columns.push('pharmacy');
    }
    columns.push('reason', 'requested', 'status');
    if (this.isManager()) {
      columns.push('actions');
    }
    return columns;
  }

  ngOnInit(): void {
    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    this.loadPagedData();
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

  onStatusChange(status: WriteOffStatus | null): void {
    this.request.status = status;
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  /** Approve / Reject: the manager, while the write-off waits (the list holds only their own pharmacy). */
  canDecide(row: ListWriteOffsQueryDto): boolean {
    return this.isManager() && row.status === WriteOffStatus.Pending;
  }

  /** The shelf no longer has the packs (dispensed or transferred since): the API would refuse the approval (409). */
  isShort(row: ListWriteOffsQueryDto): boolean {
    return row.status === WriteOffStatus.Pending && row.stockQuantity < row.quantity;
  }

  /**
   * "Odobri": the shared confirm modal with the loss spelled out (issue #20: "quantity × unit cost = loss in KM"), then
   * POST …/approve. The cost is today's average; it is the one the API freezes, unless a receipt changes it in between.
   */
  onApprove(row: ListWriteOffsQueryDto): void {
    if (this.workingId !== null) {
      return;
    }

    const params = {
      ...this.actionParams(row),
      unitCost: this.currencyPipe.transform(row.currentUnitCost, undefined, 'symbol', '1.2-4'),
      loss: this.currencyPipe.transform(row.quantity * row.currentUnitCost),
    };

    this.dialogHelper
      .confirmAction('WRITE_OFFS.APPROVE.TITLE', 'WRITE_OFFS.APPROVE.MESSAGE', 'WRITE_OFFS.APPROVE.CONFIRM', params, 'warn')
      .subscribe((confirmed) => {
        if (!confirmed) {
          return;
        }

        this.workingId = row.id;
        this.api
          .approve(row.id)
          .pipe(takeUntilDestroyed(this.destroyRef))
          .subscribe({
            next: () => {
              this.workingId = null;
              this.toaster.success(this.translate.instant('WRITE_OFFS.APPROVE.SUCCESS', params));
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

  /** "Odbij": the reject dialog asks for the required note and sends the request; true = rejected. */
  onReject(row: ListWriteOffsQueryDto): void {
    this.dialog
      .open<WriteOffRejectDialogComponent, ListWriteOffsQueryDto, boolean>(WriteOffRejectDialogComponent, {
        width: '560px',
        maxWidth: '95vw',
        data: row,
      })
      .afterClosed()
      .subscribe((rejected) => {
        if (rejected) {
          this.toaster.success(this.translate.instant('WRITE_OFFS.REJECT.SUCCESS', this.actionParams(row)));
          this.loadPagedData();
        }
      });
  }

  /** Values for the {{placeholders}} of the confirm texts and snackbars. */
  private actionParams(row: ListWriteOffsQueryDto): Record<string, unknown> {
    return {
      id: row.id,
      quantity: row.quantity,
      medication: `${row.medicationName} ${row.medicationStrength}`,
      lot: row.lotNumber,
    };
  }

  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}
