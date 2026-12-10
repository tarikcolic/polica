import { CurrencyPipe, formatDate } from '@angular/common';
import { Component, DEFAULT_CURRENCY_CODE, DestroyRef, inject, LOCALE_ID, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslateService } from '@ngx-translate/core';
import { ChartConfiguration } from 'chart.js';
import { GetChainDashboardQueryDto } from '../../../../api-services/dashboard/dashboard-api.model';
import { DashboardApiService } from '../../../../api-services/dashboard/dashboard-api.service';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';

/** The loss bars use the same red as the loss figures on the other screens (write-offs, loss report). */
const LOSS_COLOR = '#c62828';

/**
 * Polica (#21): the chain administrator's dashboard on /admin (issue #21, "Administrator (chain)"):
 *   the figure cards of the whole chain (DashboardCardsComponent),
 *   a bar chart of the write-off loss per month for the last 12 months (ng2-charts / Chart.js),
 *   a table per pharmacy: stock value and this month's loss; a row leads to the pharmacy's stock.
 * One request (GET /api/dashboard/chain) loads everything. While it runs the page shows skeletons; on an error a
 * banner with "Pokušaj ponovo".
 *
 * The chart: Chart.js draws on a <canvas>; ng2-charts' baseChart directive passes it the data and the options below.
 * The 12 months come from the API already complete (months without write-offs as 0), so the chart only maps them to
 * labels ("jan 26") and values. Axis and tooltip show KM in the bs-BA format, the same as the rest of the app.
 */
@Component({
  selector: 'app-chain-dashboard',
  standalone: false,
  templateUrl: './chain-dashboard.component.html',
  styleUrl: './chain-dashboard.component.scss',
})
export class ChainDashboardComponent extends BaseComponent implements OnInit {
  private readonly api = inject(DashboardApiService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly locale = inject(LOCALE_ID);
  /** Formats KM for the chart (axis, tooltip) like the template's currency pipe. */
  private readonly currencyPipe = new CurrencyPipe(this.locale, inject(DEFAULT_CURRENCY_CODE));

  dashboard: GetChainDashboardQueryDto | null = null;

  /** The bar chart's data: 12 labels and 12 values; built when the response arrives. */
  chartData: ChartConfiguration<'bar'>['data'] = { labels: [], datasets: [] };

  /** true when every month is 0: the chart is replaced by a short "no losses" note. */
  noLosses = false;

  /** Chart.js options: no legend (one series), KM on the Y axis and in the tooltip, fills its container. */
  readonly chartOptions: ChartConfiguration<'bar'>['options'] = {
    responsive: true,
    maintainAspectRatio: false,
    plugins: {
      legend: { display: false },
      tooltip: {
        callbacks: {
          label: (item) => this.formatKm(item.parsed.y ?? 0),
        },
      },
    },
    scales: {
      y: {
        beginAtZero: true,
        ticks: { callback: (value) => this.formatKm(Number(value)) },
      },
    },
  };

  protected readonly displayedColumns = ['pharmacy', 'stockValue', 'lossThisMonth'];

  ngOnInit(): void {
    this.load();
  }

  load(): void {
    this.startLoading();
    this.api
      .chain()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (dashboard) => {
          this.dashboard = dashboard;
          this.buildChart(dashboard);
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** 12 months → labels "jan 26" (bs-BA month names) and the loss values; one red bar per month. */
  private buildChart(dashboard: GetChainDashboardQueryDto): void {
    this.noLosses = dashboard.lossByMonth.every((x) => x.loss === 0);
    this.chartData = {
      // "2026-01-01" → a local date (not UTC midnight, which could show the previous month) → "jan 26"
      labels: dashboard.lossByMonth.map((x) => formatDate(x.month + 'T00:00:00', 'LLL yy', this.locale)),
      datasets: [
        {
          data: dashboard.lossByMonth.map((x) => x.loss),
          label: this.translate.instant('DASHBOARD.CHART.LOSS'),
          backgroundColor: LOSS_COLOR,
          borderRadius: 4,
          maxBarThickness: 40,
        },
      ],
    };
  }

  private formatKm(value: number): string {
    return this.currencyPipe.transform(value) ?? '';
  }
}
