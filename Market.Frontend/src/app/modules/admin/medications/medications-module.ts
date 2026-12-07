import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { MedicationUpsertComponent } from './medication-upsert/medication-upsert.component';
import { MedicationsRoutingModule } from './medications-routing-module';
import { MedicationsComponent } from './medications/medications.component';

/**
 * Polica (#10): the medication catalog (search page + create/edit page). Lazy-loaded at /admin/medications
 * (admin-routing-module.ts), so its code is downloaded only when someone opens the catalog.
 *
 * SharedModule brings Angular Material (incl. MatSort for the sortable headers and MatSlideToggle for "prescription
 * only"), reactive forms, the translate pipe and the shared components. Later screens that only need the autocomplete
 * (#12 purchase order lines, #15 dispensing) call MedicationsApiService.search() and do not import this module.
 */
@NgModule({
  declarations: [MedicationsComponent, MedicationUpsertComponent],
  imports: [MedicationsRoutingModule, SharedModule],
})
export class MedicationsModule {}
