import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';

/** Tab index ↔ URL word: ?tab=low opens the low stock tab; the batch tab (index 0) has no parameter. */
const LOW_STOCK_TAB = 1;

/**
 * Polica (#14): /admin/stock, the stock overview of a pharmacy ("Pregled zaliha"). Every role opens it: a manager or
 * pharmacist sees their own pharmacy, the administrator the whole chain (the backend decides, not this page).
 *
 * Only the frame: the header and two tabs. The lists are their own components:
 *   "Serije"       → StockBatchesComponent: every batch with days left, filters and sorting in the URL
 *   "Niska zaliha" → LowStockComponent: medications below their minimum
 * The open tab is kept in the URL (?tab=low), so a refresh or a link opens the same tab. The tab contents are lazy
 * (matTabContent): a tab's component is created, and its request sent, only when the tab is shown.
 */
@Component({
  selector: 'app-stock-overview',
  standalone: false,
  templateUrl: './stock-overview.component.html',
  styleUrl: './stock-overview.component.scss',
})
export class StockOverviewComponent implements OnInit {
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly isAdmin = inject(CurrentUserService).isAdmin;

  selectedTab = 0;

  ngOnInit(): void {
    // URL → tab (also on Back/Forward between the tabs)
    this.route.queryParamMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((params) => {
      this.selectedTab = params.get('tab') === 'low' ? LOW_STOCK_TAB : 0;
    });
  }

  /** A click on a tab → URL. merge keeps the batch tab's filters, so coming back shows the same list. */
  onTabChange(index: number): void {
    this.router.navigate([], {
      relativeTo: this.route,
      queryParams: { tab: index === LOW_STOCK_TAB ? 'low' : null },
      queryParamsHandling: 'merge',
    });
  }
}
