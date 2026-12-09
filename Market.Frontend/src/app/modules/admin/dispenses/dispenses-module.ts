import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { DispensableMedicationAutocompleteComponent } from './dispensable-medication-autocomplete/dispensable-medication-autocomplete.component';
import { DispenseConfirmDialogComponent } from './dispense-confirm-dialog/dispense-confirm-dialog.component';
import { DispenseDetailComponent } from './dispense-detail/dispense-detail.component';
import { DispenseNewComponent } from './dispense-new/dispense-new.component';
import { DispensesRoutingModule } from './dispenses-routing-module';
import { DispensesComponent } from './dispenses/dispenses.component';

/**
 * Polica (#15): dispensing by FEFO (history list, the new-dispense form with its medication autocomplete, the confirm
 * dialog with the allocation preview, and the detail page). Step 3 of the main flow (#3).
 * Lazy-loaded at /admin/dispenses (admin-routing-module.ts), so its code is downloaded only when someone opens it.
 * SharedModule brings Angular Material (table, autocomplete, button toggle, dialog, datepicker...), reactive forms, the
 * translate pipe and the shared components (status badge, empty state, field error, paginator, table skeleton).
 */
@NgModule({
  declarations: [
    DispensesComponent,
    DispenseNewComponent,
    DispensableMedicationAutocompleteComponent,
    DispenseConfirmDialogComponent,
    DispenseDetailComponent,
  ],
  imports: [DispensesRoutingModule, SharedModule],
})
export class DispensesModule {}
