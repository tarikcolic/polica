import { NgModule } from '@angular/core';
import { RouterModule } from '@angular/router';
import { BarController, BarElement, CategoryScale, LinearScale, Tooltip } from 'chart.js';
import { BaseChartDirective, provideCharts } from 'ng2-charts';
import { SharedModule } from '../../shared/shared-module';
import { ChainDashboardComponent } from './chain-dashboard/chain-dashboard.component';
import { DashboardCardsComponent } from './dashboard-cards/dashboard-cards.component';
import { PharmacyDashboardComponent } from './pharmacy-dashboard/pharmacy-dashboard.component';
import { StatCardComponent } from './stat-card/stat-card.component';

/**
 * Polica (#21): the two dashboards (chain administrator, pharmacy manager) and their building blocks. Imported by
 * AdminModule, because the start page /admin (HomeComponent) shows the dashboard of the logged-in role.
 *
 * Charts (issue #21: "ng2-charts / Chart.js"): BaseChartDirective is ng2-charts' Angular wrapper around Chart.js (a
 * standalone directive, so it goes into imports). provideCharts registers only the Chart.js parts the bar chart uses
 * (bar type, bars, the category X axis, the linear Y axis, tooltips) instead of all of Chart.js, which keeps the
 * bundle smaller.
 */
@NgModule({
  declarations: [StatCardComponent, DashboardCardsComponent, ChainDashboardComponent, PharmacyDashboardComponent],
  // RouterModule: routerLink / queryParams on the cards (every card links to its filtered list); SharedModule does
  // not export it (the feature modules get it from their own routing module).
  imports: [SharedModule, RouterModule, BaseChartDirective],
  providers: [provideCharts({ registerables: [BarController, BarElement, CategoryScale, LinearScale, Tooltip] })],
  exports: [ChainDashboardComponent, PharmacyDashboardComponent],
})
export class DashboardModule {}
