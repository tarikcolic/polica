import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { LowStockComponent } from './low-stock/low-stock.component';
import { ShelfLocationDialogComponent } from './shelf-location-dialog/shelf-location-dialog.component';
import { StockBatchesComponent } from './stock-batches/stock-batches.component';
import { StockOverviewComponent } from './stock-overview/stock-overview.component';
import { StockRoutingModule } from './stock-routing-module';
import { WriteOffProposeModule } from '../write-offs/propose/write-off-propose-module';

/**
 * Polica (#14): the stock overview of a pharmacy (page with two tabs, the two lists and the shelf location dialog).
 * Lazy-loaded at /admin/stock (admin-routing-module.ts), so its code is downloaded only when someone opens it.
 *
 * SharedModule brings Angular Material (tabs, table, sort, menu, dialog, datepicker, slide toggle), reactive forms,
 * the translate pipe and the shared components (paginator bar, empty state, table skeleton, field error).
 * The write-off (#20) and transfer (#18) dialogs will be added to this module, next to the shelf location dialog,
 * because they start from a row of the batch list.
 */
@NgModule({
  declarations: [StockOverviewComponent, StockBatchesComponent, LowStockComponent, ShelfLocationDialogComponent],
  // WriteOffProposeModule (#20): the "Predloži otpis" dialog opened from the row menu of the batches tab
  imports: [StockRoutingModule, SharedModule, WriteOffProposeModule],
})
export class StockModule {}
