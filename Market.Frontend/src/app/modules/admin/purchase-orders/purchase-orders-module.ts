import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { MedicationAutocompleteComponent } from './medication-autocomplete/medication-autocomplete.component';
import { PurchaseOrderDetailComponent } from './purchase-order-detail/purchase-order-detail.component';
import { PurchaseOrderEditComponent } from './purchase-order-edit/purchase-order-edit.component';
import { PurchaseOrdersRoutingModule } from './purchase-orders-routing-module';
import { PurchaseOrdersComponent } from './purchase-orders/purchase-orders.component';
import { GoodsReceiptComponent } from './goods-receipt/goods-receipt.component';

/**
 * Polica (#12): purchase orders (list, detail, create/edit page and the medication autocomplete of a line).
 * Lazy-loaded at /admin/purchase-orders (admin-routing-module.ts), so its code is downloaded only when someone opens
 * the orders. SharedModule brings Angular Material (table, datepicker, autocomplete...), reactive forms, the
 * translate pipe and the shared components (status badge, empty state, field error, paginator).
 * Polica (#13): the goods receipt page (GoodsReceiptComponent) belongs here too; it starts from an order's detail page.
 */
@NgModule({
  declarations: [
    PurchaseOrdersComponent,
    PurchaseOrderDetailComponent,
    PurchaseOrderEditComponent,
    MedicationAutocompleteComponent,
    // Polica (#13)
    GoodsReceiptComponent,
  ],
  imports: [PurchaseOrdersRoutingModule, SharedModule],
})
export class PurchaseOrdersModule {}
