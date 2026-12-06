import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { EmployeeUpsertComponent } from './employee-upsert/employee-upsert.component';
import { EmployeesRoutingModule } from './employees-routing-module';
import { EmployeesComponent } from './employees/employees.component';

/**
 * Polica (#8): the employees of the chain (list + create/edit page). Lazy-loaded at /admin/employees
 * (admin-routing-module.ts), so its code is downloaded only when an administrator opens it.
 *
 * SharedModule brings Angular Material, forms, the translate pipe and the shared components (paginator bar,
 * table skeleton, empty state, status badge, field error). The pharmacy dropdown comes from
 * PharmaciesApiService.lookup() (providedIn: 'root'), so PharmaciesModule is not imported here.
 */
@NgModule({
  declarations: [EmployeesComponent, EmployeeUpsertComponent],
  imports: [EmployeesRoutingModule, SharedModule],
})
export class EmployeesModule {}
