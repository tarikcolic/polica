import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslateService } from '@ngx-translate/core';
import { Subscription } from 'rxjs';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { WriteOffReasonLookupQueryDto } from '../../../../api-services/write-off-reasons/write-off-reasons-api.model';
import { WriteOffReasonsApiService } from '../../../../api-services/write-off-reasons/write-off-reasons-api.service';
import { LossReportRequest, LossReportRowDto } from '../../../../api-services/write-offs/write-offs-api.model';
import { WriteOffsApiService } from '../../../../api-services/write-offs/write-offs-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';

/** One option of the month selects: the API value ("2026-12-01") and a Date for the label ("decembar 2026"). */
interface MonthOption {
  value: string;
  date: Date;
}

/** How many months back the selects offer (three years is enough for a seminar project's data). */
const MONTHS_BACK = 36;

/**
 * Polica (#20): /admin/write-offs/losses, the loss report (issue #20: "Loss report page with filters and total";
 * backend: "approved write-offs, filters month range, pharmacy (admin), reason; total loss in KM").
 *
 * The month range is two selects (from / to), default the last 12 months, the same default as the API. The totals
 * (packs and KM) come from the API for the WHOLE filter, not only for the visible page, and stand in a summary card
 * above the table. Administrator: the whole chain or one pharmacy; manager: always their own pharmacy (the API scopes it).
 * Built like the other paged lists: BaseListPagedComponent gives the paging; the rows are response.rows.
 */
@Component({
  selector: 'app-loss-report',
  standalone: false,
  templateUrl: './loss-report.component.html',
  styleUrl: './loss-report.component.scss',
})
export class LossReportComponent extends BaseListPagedComponent<LossReportRowDto, LossReportRequest> implements OnInit {
  private readonly api = inject(WriteOffsApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly reasonsApi = inject(WriteOffReasonsApiService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly currentUser = inject(CurrentUserService);
  readonly isAdmin = this.currentUser.isAdmin;

  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;

  /** The month options, newest first. */
  readonly months: MonthOption[] = buildMonthOptions(MONTHS_BACK);

  pharmacies: PharmacyLookupQueryDto[] = [];
  reasons: WriteOffReasonLookupQueryDto[] = [];

  /** Totals of the whole filter (from the API). */
  totalLoss = 0;
  totalQuantity = 0;

  hasLoaded = false;
  private loadSubscription?: Subscription;

  constructor() {
    super();
    this.request = new LossReportRequest();
    // The last 12 months including the current one (months[0] is the current month): the API's default too.
    this.request.toMonth = this.months[0].value;
    this.request.fromMonth = this.months[11].value;
  }

  /** Column order: the pharmacy only for the administrator. */
  get displayedColumns(): string[] {
    const columns = ['approvedAt'];
    if (this.isAdmin()) {
      columns.push('pharmacy');
    }
    columns.push('medication', 'reason', 'quantity', 'unitCost', 'loss', 'people');
    return columns;
  }

  get hasFilters(): boolean {
    return this.request.pharmacyId != null || this.request.writeOffReasonId != null;
  }

  ngOnInit(): void {
    this.reasonsApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((items) => (this.reasons = items));

    if (this.isAdmin()) {
      this.pharmaciesApi
        .lookup()
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe((items) => (this.pharmacies = items));
    }

    this.loadPagedData();
  }

  protected loadPagedData(): void {
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .losses(this.request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (report) => {
          this.stopLoading();
          this.hasLoaded = true;
          this.totalLoss = report.totalLoss;
          this.totalQuantity = report.totalQuantity;
          this.handlePageResult(report.rows);
        },
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  retry(): void {
    this.loadPagedData();
  }

  /**
   * A new first month. When it is after the last month, the last month follows it, so the range never runs backwards
   * (the API would answer 400). The values are "yyyy-MM-01" strings, so they compare correctly as text.
   */
  onFromMonthChange(value: string): void {
    this.request.fromMonth = value;
    if (this.request.toMonth! < value) {
      this.request.toMonth = value;
    }
    this.reloadFromFirstPage();
  }

  /** A new last month; the first month follows it back when needed (same reason as above). */
  onToMonthChange(value: string): void {
    this.request.toMonth = value;
    if (this.request.fromMonth! > value) {
      this.request.fromMonth = value;
    }
    this.reloadFromFirstPage();
  }

  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  onReasonChange(reasonId: number | null): void {
    this.request.writeOffReasonId = reasonId;
    this.reloadFromFirstPage();
  }

  clearFilters(): void {
    this.request.pharmacyId = null;
    this.request.writeOffReasonId = null;
    this.reloadFromFirstPage();
  }

  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }
}

/** The current month and the <paramref name="count"/> − 1 before it, newest first, as "yyyy-MM-01" + Date. */
function buildMonthOptions(count: number): MonthOption[] {
  const now = new Date();
  const options: MonthOption[] = [];
  for (let i = 0; i < count; i++) {
    const date = new Date(now.getFullYear(), now.getMonth() - i, 1);
    const value = `${date.getFullYear()}-${String(date.getMonth() + 1).padStart(2, '0')}-01`;
    options.push({ value, date });
  }
  return options;
}
