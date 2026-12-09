import { Component, DestroyRef, EventEmitter, inject, Input, OnChanges, Output, SimpleChanges } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslateService } from '@ngx-translate/core';
import { Subscription } from 'rxjs';
import {
  GetTransferSuggestionsQueryDto,
  GetTransferSuggestionsQueryItemDto,
} from '../../../../../api-services/stock/stock-api.model';
import { StockApiService } from '../../../../../api-services/stock/stock-api.service';
import { BaseComponent } from '../../../../../core/components/base-classes/base-component';
import { getErrorMessage } from '../../../../../core/interceptors/error-logging-interceptor.service';

/**
 * Polica (#17): the transfer destination suggestion panel (step 5 of the main flow, #3): for one batch, the other
 * active pharmacies that sell its medication fastest, with their consumption, current stock and the packs they are
 * expected to sell before the batch expires.
 *
 * A building block, not a page: it only needs the stock item, so the same panel is used
 *   - in the dialog opened from an expiry alert row (#16, TransferSuggestionsDialogComponent), and
 *   - in step 2 of the transfer stepper (#18), where [quantityToMove] is the quantity chosen in step 1.
 * Declared and exported by TransferSuggestionsModule; a feature module imports that module to use it.
 *
 * The numbers come from the backend (GET /api/stock/{id}/transfer-suggestions, one SQL query); the panel only adds the
 * mark "can sell all of it" (estimatedSellThrough ≥ quantity to move), because that depends on the quantity the user
 * chooses here, not on the database.
 * Four states, as on the list pages: error (banner + retry) → loading (skeleton) → expired batch / no demand (message
 * with the write-off link) → table.
 *
 * Polica (#18): in the stepper the panel is also a PICKER: with [selectable]="true" every row gets a "choose" button
 * (and the row itself is clickable), a click emits (pharmacySelected) with that pharmacy's Id, and [selectedPharmacyId]
 * highlights the chosen row. The stepper keeps the choice in its own form (the destination select), so the panel stays
 * stateless and the dialog of #17 (selectable false) is unchanged.
 */
@Component({
  selector: 'app-transfer-suggestions-panel',
  standalone: false,
  templateUrl: './transfer-suggestions-panel.component.html',
  styleUrl: './transfer-suggestions-panel.component.scss',
})
export class TransferSuggestionsPanelComponent extends BaseComponent implements OnChanges {
  private readonly api = inject(StockApiService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** The stock item (batch in the source pharmacy) to find destinations for. A new value loads again. */
  @Input({ required: true }) stockItemId!: number;

  /**
   * Packs the user wants to move. null (default) = the whole batch, i.e. the source quantity from the response
   * (the alert row moves everything); the stepper (#18) passes the quantity chosen in its step 1.
   */
  @Input() quantityToMove: number | null = null;

  /** Polica (#18): true = rows can be chosen as the destination (stepper step 2); false (default) = read-only (#17 dialog). */
  @Input() selectable = false;

  /** Polica (#18): the destination chosen in the host's form; its row is highlighted. null = none. */
  @Input() selectedPharmacyId: number | null = null;

  /** Polica (#18): emits the pharmacy Id of the row the user chose (only when selectable). */
  @Output() readonly pharmacySelected = new EventEmitter<number>();

  /** The last answer of the API; undefined until the first one arrives. */
  result?: GetTransferSuggestionsQueryDto;

  /** Table columns; the "choose" column only when the panel is a picker (#18). */
  protected get displayedColumns(): string[] {
    const columns = ['pharmacy', 'consumption', 'currentStock', 'estimatedSellThrough'];
    return this.selectable ? ['select', ...columns] : columns;
  }

  private loadSubscription?: Subscription;

  ngOnChanges(changes: SimpleChanges): void {
    // Only a different stock item needs new data; a changed quantityToMove just changes the marks (template).
    if (changes['stockItemId']) {
      this.load();
    }
  }

  /** The quantity the marks compare with: the one given by the host, or the whole batch. */
  get effectiveQuantity(): number {
    return this.quantityToMove ?? this.result?.quantity ?? 0;
  }

  /** true = the batch has expired (0 days left or fewer): no transfer is possible any more (#18 refuses it). */
  get isExpired(): boolean {
    return !!this.result && this.result.daysUntilExpiry <= 0;
  }

  /**
   * The mark of issue #17: this pharmacy is expected to sell at least the packs being moved before they expire.
   * Nothing to move (0 packs) marks no row.
   */
  coversQuantity(row: GetTransferSuggestionsQueryItemDto): boolean {
    return this.effectiveQuantity > 0 && row.estimatedSellThrough >= this.effectiveQuantity;
  }

  /** Polica (#18): a click on a row or its button chooses that pharmacy (only when the panel is a picker). */
  choose(row: GetTransferSuggestionsQueryItemDto): void {
    if (this.selectable) {
      this.pharmacySelected.emit(row.pharmacyId);
    }
  }

  /** "Pokušaj ponovo" in the error banner. */
  retry(): void {
    this.load();
  }

  private load(): void {
    // A newer load cancels an older one still running, so an older answer never replaces the newer one.
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .transferSuggestions(this.stockItemId)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (result) => {
          this.result = result;
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          this.result = undefined;
          this.stopLoading(getErrorMessage(err, this.translate));
        },
      });
  }
}
