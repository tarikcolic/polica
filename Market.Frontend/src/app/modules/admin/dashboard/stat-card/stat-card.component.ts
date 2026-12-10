import { Component, Input } from '@angular/core';
import { Params } from '@angular/router';

/** The colour of a card: the meaning of its number (neutral, needs attention, a loss). */
export type StatCardTone = 'primary' | 'neutral' | 'warning' | 'danger';

/**
 * Polica (#21): one figure card of a dashboard: an icon, a label, a big value and an optional small hint, and the
 * whole card is a link to the filtered list behind the number (issue #21: "each card links to the filtered list").
 * The parent formats the value (KM or a count), so this component only lays it out.
 */
@Component({
  selector: 'app-stat-card',
  standalone: false,
  templateUrl: './stat-card.component.html',
  styleUrl: './stat-card.component.scss',
})
export class StatCardComponent {
  /** Material icon name, e.g. "inventory_2". */
  @Input({ required: true }) icon!: string;

  /** Translation key of the label, e.g. 'DASHBOARD.CARDS.STOCK_VALUE'. */
  @Input({ required: true }) labelKey!: string;

  /** The figure, already formatted ("1.234,50 KM" or "12"). */
  @Input({ required: true }) value!: string | number | null;

  /** Optional translation key of a small line under the value, with its {{params}}. */
  @Input() hintKey?: string;
  @Input() hintParams?: Record<string, unknown>;

  @Input() tone: StatCardTone = 'neutral';

  /** The most important figure: a larger card (issue #21: "most important figure top-left"). */
  @Input() featured = false;

  /** Where a click leads: the list and its filter. */
  @Input({ required: true }) link!: string;
  @Input() queryParams?: Params;
}
