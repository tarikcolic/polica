import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { myAuthData, myAuthGuard } from '../../../core/guards/my-auth-guard';
import { unsavedChangesGuard } from '../../shared/guards/unsaved-changes.guard';
import { PurchaseOrderDetailComponent } from './purchase-order-detail/purchase-order-detail.component';
import { PurchaseOrderEditComponent } from './purchase-order-edit/purchase-order-edit.component';
import { PurchaseOrdersComponent } from './purchase-orders/purchase-orders.component';
import { GoodsReceiptComponent } from './goods-receipt/goods-receipt.component';

/**
 * Polica (#12): routes of the purchase orders, relative to /admin/purchase-orders.
 *
 * The parent route in admin-routing-module.ts lets in every logged-in role (#13: the pharmacist reads orders too). Creating and editing are for a manager only, so those two
 * pages add requireManager here (the API's "Manager" policy). The guards only hide pages; the API checks the same
 * roles and, in the handlers, the pharmacy.
 * Order of the routes: 'new' before ':id', otherwise "new" would be read as an id.
 * canDeactivate: leaving the form with unsaved changes asks for confirmation (shared guard from the starter).
 */
const routes: Routes = [
  { path: '', component: PurchaseOrdersComponent },
  {
    path: 'new',
    component: PurchaseOrderEditComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requireManager: true }),
    canDeactivate: [unsavedChangesGuard],
  },
  // read-only view with the status actions; the administrator and the manager
  { path: ':id', component: PurchaseOrderDetailComponent },
  // Polica (#13): goods receipt against an order, for a manager OR pharmacist (the API's "PharmacyStaff" policy)
  {
    path: ':id/receive',
    component: GoodsReceiptComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requirePharmacyStaff: true }),
    canDeactivate: [unsavedChangesGuard],
  },
  {
    path: ':id/edit',
    component: PurchaseOrderEditComponent,
    canActivate: [myAuthGuard],
    data: myAuthData({ requireManager: true }),
    canDeactivate: [unsavedChangesGuard],
  },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  // exporting RouterModule makes routerLink available in the components of PurchaseOrdersModule
  exports: [RouterModule],
})
export class PurchaseOrdersRoutingModule {}
