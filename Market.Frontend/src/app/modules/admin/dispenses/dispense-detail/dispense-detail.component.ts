import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { GetDispenseByIdQueryDto } from '../../../../api-services/dispenses/dispenses-api.model';
import { DispensesApiService } from '../../../../api-services/dispenses/dispenses-api.service';
import { BaseComponent } from '../../../../core/components/base-classes/base-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { APP_DATE_TIME_FORMAT } from '../../../../core/locale/app-locale';
import { ToasterService } from '../../../../core/services/toaster.service';
import { dispenseTypeLook } from '../dispense-type';

/**
 * Polica (#15): /admin/dispenses/{id}, the read-only view of one dispense: the header (number, type, prescription,
 * pharmacy, who and when) and its rows, i.e. which LOTS the FEFO allocator took, with the cost snapshot of each.
 * Every role may open it; the API answers 403 for another pharmacy's dispense (staff) and 404 for a wrong id, and the
 * page then goes back to the list. There are no actions: a dispense is never changed.
 */
@Component({
  selector: 'app-dispense-detail',
  standalone: false,
  templateUrl: './dispense-detail.component.html',
  styleUrl: './dispense-detail.component.scss',
})
export class DispenseDetailComponent extends BaseComponent implements OnInit {
  private readonly api = inject(DispensesApiService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly typeLook = dispenseTypeLook;
  protected readonly dateTimeFormat = APP_DATE_TIME_FORMAT;

  /** Columns of the rows table (one row per lot used). */
  readonly displayedColumns = ['medication', 'atcCode', 'lot', 'expiryDate', 'quantity', 'unitCost', 'lineCost'];

  /** The dispense as the server sent it; null until loaded. */
  dispense: GetDispenseByIdQueryDto | null = null;

  /** All packs of the dispense, for the footer of the table. */
  get totalQuantity(): number {
    return this.dispense?.items.reduce((sum, item) => sum + item.quantity, 0) ?? 0;
  }

  ngOnInit(): void {
    const id = Number(this.route.snapshot.paramMap.get('id'));
    this.startLoading();

    this.api
      .getById(id)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (dispense) => {
          this.dispense = dispense;
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          // 404 (wrong id) or 403 (another pharmacy's dispense): say why and go back to the list.
          // 403 already got its snackbar from errorLoggingInterceptor.
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.router.navigate(['/admin/dispenses']);
        },
      });
  }
}
