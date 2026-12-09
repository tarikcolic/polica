import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { StockOverviewComponent } from './stock-overview/stock-overview.component';

/**
 * Polica (#14): routes of the stock overview, relative to /admin/stock. One page; its tab, filters, sorting and page
 * are query parameters (?tab=low, ?q=…), not separate routes.
 * The parent route in admin-routing-module.ts lets in every logged-in role; the API scopes the data by pharmacy.
 */
const routes: Routes = [{ path: '', component: StockOverviewComponent }];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  exports: [RouterModule],
})
export class StockRoutingModule {}
