import { Component, Input } from '@angular/core';
import { DashboardCardsDto } from '../../../../api-services/dashboard/dashboard-api.model';

/**
 * Polica (#21): the row of figure cards that BOTH dashboards show (issue #21: "Manager: same cards scoped to the
 * pharmacy"); the API already scoped the numbers. Every card links to the list that shows exactly those rows:
 *   stock value          → stock overview sorted by value (highest first)
 *   expired stock value  → stock overview, level "Istekla"
 *   Second / First level → stock overview, that level
 *   open orders          → purchase orders, "Otvorene" (Sent + PartiallyReceived)
 *   transfers in progress→ transfers, "U toku" (Requested + Approved + Shipped)
 * The stock value is the first card (top-left, larger): the most important figure (issue #21).
 */
@Component({
  selector: 'app-dashboard-cards',
  standalone: false,
  templateUrl: './dashboard-cards.component.html',
  styleUrl: './dashboard-cards.component.scss',
})
export class DashboardCardsComponent {
  @Input({ required: true }) cards!: DashboardCardsDto;
}
