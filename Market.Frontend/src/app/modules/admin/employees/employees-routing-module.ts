import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { unsavedChangesGuard } from '../../shared/guards/unsaved-changes.guard';
import { EmployeeUpsertComponent } from './employee-upsert/employee-upsert.component';
import { EmployeesComponent } from './employees/employees.component';

/**
 * Polica (#8): routes of the employee screen, relative to /admin/employees (see admin-routing-module.ts, where the
 * administrator check sits on the parent route, so it covers all three pages).
 *
 * The create/edit form is a PAGE (its own URL), like the pharmacy form (#7). The same component serves both URLs;
 * it reads ":id" from the route to know whether it edits.
 * canDeactivate: leaving the form with unsaved changes asks for confirmation (shared guard from the starter).
 */
const routes: Routes = [
  { path: '', component: EmployeesComponent },
  { path: 'new', component: EmployeeUpsertComponent, canDeactivate: [unsavedChangesGuard] },
  { path: ':id/edit', component: EmployeeUpsertComponent, canDeactivate: [unsavedChangesGuard] },
];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  // exporting RouterModule makes routerLink available in the components of EmployeesModule
  exports: [RouterModule],
})
export class EmployeesRoutingModule {}
