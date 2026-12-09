import { NgModule } from '@angular/core';
import { SharedModule } from '../../shared/shared-module';
import { ExpiryAlertsRoutingModule } from './expiry-alerts-routing-module';
import { ExpiryAlertsComponent } from './expiry-alerts/expiry-alerts.component';

/**
 * Polica (#16): the expiry alert list (step 4 of the main flow, #3). Lazy-loaded at /admin/expiry-alerts
 * (admin-routing-module.ts). SharedModule brings Angular Material, reactive forms, the translate pipe and the shared
 * components (status badge, empty state, paginator, table skeleton).
 * The "request transfer" (#18) and "propose write-off" (#20) row actions are added by those issues.
 */
@NgModule({
  declarations: [ExpiryAlertsComponent],
  imports: [ExpiryAlertsRoutingModule, SharedModule],
})
export class ExpiryAlertsModule {}
