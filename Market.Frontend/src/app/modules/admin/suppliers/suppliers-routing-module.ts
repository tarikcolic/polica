import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { unsavedChangesGuard } from '../../shared/guards/unsaved-changes.guard';
import { SupplierUpsertComponent } from './supplier-upsert/supplier-upsert.component';
import { SuppliersComponent } from './suppliers/suppliers.component';

/**
 * Polica (#9): routes of the supplier registry, relative to /admin/suppliers (see admin-routing-module.ts, where the
 * administrator check sits on the parent route, so it covers all three pages).
 *
 * The create/edit form is a PAGE (its own URL), like the pharmacy form (#7). The same component serves both URLs;
 * it reads ":id" from the route to know whether it edits.
 * canDeactivate: leaving the form with unsaved changes asks for confirmation (shared guard from the starter).
 */
const routes: Routes = [
  { path: '', component: SuppliersComponent },
  { path: 'new', component: SupplierUpsertComponent, canDeactivate: [unsavedChangesGuard] },
  { path: ':id/edit', component: SupplierUpsertComponent, canDeactivate: [unsavedChangesGuard] },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  // exporting RouterModule makes routerLink available in the components of SuppliersModule
  exports: [RouterModule],
})
export class SuppliersRoutingModule {}
