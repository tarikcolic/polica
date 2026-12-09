import { NgModule } from '@angular/core';
import { RouterModule, Routes } from '@angular/router';
import { ExpiryAlertsComponent } from './expiry-alerts/expiry-alerts.component';

/**
 * Polica (#16): routes of the expiry alerts, relative to /admin/expiry-alerts. One page; its filters are component
 * state. The parent route in admin-routing-module.ts lets in every logged-in role; the API scopes the data by pharmacy
 * and checks who may acknowledge (manager or pharmacist) and who may run the job (administrator).
 */
const routes: Routes = [{ path: '', component: ExpiryAlertsComponent }];

@NgModule({
  imports: [RouterModule.forChild(routes)],
  exports: [RouterModule],
})
export class ExpiryAlertsRoutingModule {}
