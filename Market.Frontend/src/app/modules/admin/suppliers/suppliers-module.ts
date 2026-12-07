import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { SupplierUpsertComponent } from './supplier-upsert/supplier-upsert.component';
import { SuppliersRoutingModule } from './suppliers-routing-module';
import { SuppliersComponent } from './suppliers/suppliers.component';

/**
 * Polica (#9): the supplier registry (list + create/edit page). Lazy-loaded at /admin/suppliers
 * (admin-routing-module.ts), so its code is downloaded only when an administrator opens it.
 *
 * SharedModule brings Angular Material, forms, the translate pipe and the shared components (paginator bar, table
 * skeleton, empty state, status badge, field error). The async JIB validator is a plain function
 * (validators/unique-tax-number.validator.ts), not a component, so it is not declared here. The purchase order form
 * (#12) only needs SuppliersApiService.lookup() and does not import this module.
 */
@NgModule({
  declarations: [SuppliersComponent, SupplierUpsertComponent],
  imports: [SuppliersRoutingModule, SharedModule],
})
export class SuppliersModule {}
