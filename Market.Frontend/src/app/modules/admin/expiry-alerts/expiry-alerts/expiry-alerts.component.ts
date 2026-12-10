import { Component, computed, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl } from '@angular/forms';
import { MatDialog } from '@angular/material/dialog';
import { Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { debounceTime, distinctUntilChanged, map, Subscription } from 'rxjs';
import {
  ExpiryAlertResolution,
  ListExpiryAlertsQueryDto,
  ListExpiryAlertsRequest,
} from '../../../../api-services/expiry-alerts/expiry-alerts-api.model';
import { ExpiryAlertsApiService } from '../../../../api-services/expiry-alerts/expiry-alerts-api.service';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { ExpiryAlertLevel } from '../../../../api-services/stock/stock-api.model';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ExpiryAlertBadgeService } from '../../../../core/services/expiry-alert-badge.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { EXPIRY_ALERT_LEVELS, expiryBadge } from '../../stock/expiry-badge';
import {
  TransferSuggestionsDialogComponent,
  TransferSuggestionsDialogData,
} from '../../transfers/suggestions/transfer-suggestions-dialog/transfer-suggestions-dialog.component';
import { resolutionLook } from '../alert-resolution';
import {
  WriteOffProposeDialogComponent,
  WriteOffProposeDialogData,
} from '../../write-offs/propose/write-off-propose-dialog.component';

/** Wait this long after the last key press before searching (as in the stock overview, #14). */
const SEARCH_DEBOUNCE_MS = 400;

/** Values of the "acknowledged" select: the API's true / false / null as select options. */
type AcknowledgedFilter = 'no' | 'yes' | 'all';

/**
 * Polica (#16): /admin/expiry-alerts, the expiry alert list (issue #16, "Alert list").
 *   manager or pharmacist → the alerts of their own pharmacy, with "Potvrdi" (acknowledge) on each new one;
 *   administrator         → the whole chain, read-only, with a pharmacy filter and column, plus "Pokreni provjeru"
 *                           (run the job now; issue #16: "administrator endpoint to run it on demand").
 * The backend scopes the data and checks the roles (ExpiryAlertsController and its handlers).
 * Polica (#17): a manager and the administrator also get "Prijedlog transfera" on every row whose batch is still on the
 * shelf; it opens the transfer suggestion dialog (TransferSuggestionsModule).
 * Polica (#18): a manager also gets "Zatraži transfer", which opens the transfer stepper with the batch prefilled.
 *
 * The default view is "not acknowledged" with resolved alerts hidden: exactly what the bell in the header counts
 * (ExpiryAlertBadgeService), so the number on the bell and the number of rows here agree. After an acknowledge or a run
 * the list reloads and the bell is refreshed at once.
 * Built like the other lists: BaseComponent → BaseListComponent → BaseListPagedComponent (paging) → this class.
 */
@Component({
  selector: 'app-expiry-alerts',
  standalone: false,
  templateUrl: './expiry-alerts.component.html',
  styleUrl: './expiry-alerts.component.scss',
})
export class ExpiryAlertsComponent
  extends BaseListPagedComponent<ListExpiryAlertsQueryDto, ListExpiryAlertsRequest>
  implements OnInit
{
  private readonly api = inject(ExpiryAlertsApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly badge = inject(ExpiryAlertBadgeService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);

  /** Signals from the decoded JWT; they only choose what the page shows (the API checks the roles again). */
  private readonly currentUser = inject(CurrentUserService);
  readonly isAdmin = this.currentUser.isAdmin;
  readonly isStaff = computed(() => this.currentUser.isManager() || this.currentUser.isEmployee());

  /**
   * Polica (#17): who may see the transfer suggestion: the manager (the list shows only their own pharmacy, so every
   * row is a batch of theirs) and the administrator. Not a pharmacist: requesting a transfer is the manager's decision
   * (#18). The API checks the same rule (GET api/stock/{id}/transfer-suggestions, 403 otherwise).
   */
  readonly canSeeTransferSuggestions = computed(() => this.currentUser.isAdmin() || this.currentUser.isManager());

  /** Polica (#18): only a manager requests a transfer (the API's "Manager" policy on POST api/transfers). */
  readonly isManager = this.currentUser.isManager;

  /** Used by the template: the level pill (shared with the stock overview, #14), resolution badge, level options. */
  protected readonly expiryBadge = expiryBadge;
  protected readonly resolutionLook = resolutionLook;
  protected readonly levels = EXPIRY_ALERT_LEVELS;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;

  /** Filter options for the administrator. */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** The search box (medication name, ATC prefix, lot prefix); sent after a pause in typing. */
  readonly search = new FormControl('', { nonNullable: true });

  /** The current value of the "acknowledged" select (the default "no" matches the bell). */
  acknowledgedFilter: AcknowledgedFilter = 'no';

  /** false until the first page arrives: the template shows the table skeleton instead of an empty table. */
  hasLoaded = false;

  /** Id of the alert being acknowledged (its button shows a spinner and the others wait); null = none. */
  workingId: number | null = null;

  /** true while the administrator's "run now" request runs. */
  isRunning = false;

  private loadSubscription?: Subscription;

  constructor() {
    super();
    // Default view = what the bell counts: not acknowledged, resolved hidden (includeResolved false by default).
    this.request = new ListExpiryAlertsRequest();
    this.request.acknowledged = false;
    this.request.includeResolved = false;
  }

  /**
   * Column order; the pharmacy column only for the administrator. The action column for staff (acknowledge) and, from
   * #17, for the administrator too (transfer suggestion).
   */
  get displayedColumns(): string[] {
    const columns = ['medication', 'lot', 'expiryDate', 'level', 'quantity', 'shelfLocation', 'createdAt', 'status'];
    if (this.isAdmin()) {
      columns.unshift('pharmacy');
    }
    if (this.isStaff() || this.canSeeTransferSuggestions()) {
      // also covers the transfer request of #18 (manager = staff)
      columns.push('actions');
    }
    return columns;
  }

  /**
   * Polica (#17): the "Prijedlog transfera" button is shown only while the batch is still on the shelf: an open alert
   * (not sold out, transferred or written off) with packs left. A resolved alert has nothing left to move.
   */
  canSuggestTransfer(row: ListExpiryAlertsQueryDto): boolean {
    return this.canSeeTransferSuggestions() && row.resolution === ExpiryAlertResolution.None && row.quantity > 0;
  }

  /**
   * Polica (#18): "Zatraži transfer" is offered to a manager while the batch can still be moved: an open alert with packs
   * left and NOT expired (days left > 0; an expired batch is written off instead, #20). The stepper and the API check the
   * same rules (plus the packs already promised to other transfers).
   */
  canRequestTransfer(row: ListExpiryAlertsQueryDto): boolean {
    return this.isManager() && row.resolution === ExpiryAlertResolution.None && row.quantity > 0 && row.daysLeft > 0;
  }

  /**
   * Polica (#20): a pharmacist or manager may propose a write-off of an alert's batch while it still has packs (the
   * alert is open). Typical case: the Expired alert, nothing left to do but write the packs off.
   */
  canProposeWriteOff(row: ListExpiryAlertsQueryDto): boolean {
    return this.isStaff() && row.resolution === ExpiryAlertResolution.None && row.quantity > 0;
  }

  /**
   * Polica (#20): opens the "Predloži otpis" dialog for the alert's batch (issue #20: "Propose write-off from the alert
   * list"). When the manager later approves it and the shelf is empty, the alert gets Resolution = WrittenOff (#16).
   */
  proposeWriteOff(row: ListExpiryAlertsQueryDto): void {
    this.dialog.open<WriteOffProposeDialogComponent, WriteOffProposeDialogData, boolean>(WriteOffProposeDialogComponent, {
      width: '560px',
      maxWidth: '95vw',
      data: { stockItemId: row.stockItemId },
    });
  }

  /**
   * Polica (#18): opens the transfer stepper with this alert's batch already chosen (acceptance criterion of #18:
   * "request from an alert row prefills the batch"). The stock item travels in the URL, so the stepper loads it itself.
   */
  requestTransfer(row: ListExpiryAlertsQueryDto): void {
    this.router.navigate(['/admin/transfers/new'], { queryParams: { stockItemId: row.stockItemId } });
  }

  /**
   * Polica (#17): opens the transfer suggestion for the alert's batch (step 5 of the flow). No quantity is passed: from
   * an alert the whole batch is to be moved, so the panel compares the estimates with all its packs. Read-only, so
   * nothing is reloaded when the dialog closes.
   */
  openTransferSuggestions(row: ListExpiryAlertsQueryDto): void {
    this.dialog.open<TransferSuggestionsDialogComponent, TransferSuggestionsDialogData>(
      TransferSuggestionsDialogComponent,
      {
        width: '760px',
        maxWidth: '95vw',
        data: { stockItemId: row.stockItemId },
      }
    );
  }

  /** true when the user changed any filter from the default view; the empty state then offers "reset filters". */
  get hasFilters(): boolean {
    const r = this.request;
    return !!r.search || r.level != null || r.pharmacyId != null || !!r.includeResolved || this.acknowledgedFilter !== 'no';
  }

  ngOnInit(): void {
    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    // Search: trimmed text after a pause in typing; the same text twice sends no second request.
    this.search.valueChanges
      .pipe(
        map((text) => text.trim()),
        debounceTime(SEARCH_DEBOUNCE_MS),
        distinctUntilChanged(),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((text) => {
        this.request.search = text || null;
        this.reloadFromFirstPage();
      });

    this.initList(); // → loadData() → loadPagedData()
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

  // === Filters: each one starts again on page 1 ===

  onLevelChange(level: ExpiryAlertLevel | null): void {
    this.request.level = level;
    this.reloadFromFirstPage();
  }

  onAcknowledgedChange(value: AcknowledgedFilter): void {
    this.acknowledgedFilter = value;
    // 'no' → false, 'yes' → true, 'all' → null (no filter); buildHttpParams leaves null out of the URL
    this.request.acknowledged = value === 'all' ? null : value === 'yes';
    this.reloadFromFirstPage();
  }

  onIncludeResolvedChange(includeResolved: boolean): void {
    this.request.includeResolved = includeResolved;
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  /** Back to the default view (= what the bell counts), in one load. */
  resetFilters(): void {
    this.search.setValue('', { emitEvent: false });
    this.acknowledgedFilter = 'no';
    this.request.search = null;
    this.request.level = null;
    this.request.pharmacyId = null;
    this.request.acknowledged = false;
    this.request.includeResolved = false;
    this.reloadFromFirstPage();
  }

  /** "Potvrdi": POST …/acknowledge, then reload the page and the bell. */
  acknowledge(row: ListExpiryAlertsQueryDto): void {
    if (this.workingId !== null) {
      return;
    }
    this.workingId = row.id;

    this.api
      .acknowledge(row.id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.workingId = null;
          this.toaster.success(this.translate.instant('EXPIRY_ALERTS.ACKNOWLEDGED', { lot: row.lotNumber }));
          this.afterChange();
        },
        error: (err: HttpErrorResponse) => {
          this.workingId = null;
          // 409 (a colleague acknowledged it first) or 404: say why and show the current state.
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.afterChange();
        },
      });
  }

  /** "Pokreni provjeru" (administrator): runs the job now and reports what it did. */
  runJob(): void {
    if (this.isRunning) {
      return;
    }
    this.isRunning = true;

    this.api
      .run()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.isRunning = false;
          this.toaster.success(
            this.translate.instant('EXPIRY_ALERTS.RUN_RESULT', {
              checked: result.checkedStockItems,
              created: result.createdAlerts,
            })
          );
          this.afterChange();
        },
        error: (err: HttpErrorResponse) => {
          this.isRunning = false;
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
        },
      });
  }

  /** After an acknowledge or a run: reload the current page and the bell, so both show the new state at once. */
  private afterChange(): void {
    this.loadPagedData();
    this.badge.refresh();
  }

  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}
