import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslateService } from '@ngx-translate/core';
import { debounceTime, map, Observable, Subject, Subscription } from 'rxjs';
import {
  ListEmployeesQueryDto,
  ListEmployeesRequest,
  roleTranslationKey,
  USER_ROLES,
  UserRole,
} from '../../../../api-services/employees/employees-api.model';
import { EmployeesApiService } from '../../../../api-services/employees/employees-api.service';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { BaseListPagedComponent } from '../../../../core/components/base-classes/base-list-paged-component';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { DialogHelperService } from '../../../shared/services/dialog-helper.service';

/** Values of the status filter; mapped to request.isActive (null / true / false) in onStatusChange(). */
export type EmployeeStatusFilter = 'all' | 'active' | 'inactive';

/** Wait this long after the last key press before searching (same as pharmacies and code lists). */
const SEARCH_DEBOUNCE_MS = 300;

/**
 * Polica (#8): /admin/employees, the employees of the chain (administrator only).
 *
 * How it fits together (the same structure as PharmaciesComponent from #7):
 *   BaseComponent → BaseListComponent → BaseListPagedComponent (request.paging, goToPage(), changePageSize())
 *    └ EmployeesComponent (this class): filters, loading a page, activate/deactivate
 * <app-fit-paginator-bar [vm]="this"> calls the paging methods of BaseListPagedComponent directly.
 * Create and edit are separate pages (EmployeeUpsertComponent), reached with routerLink from the template.
 *
 * The backend decides everything that matters (who may see the list, the rules on deactivation); this class only
 * hides the deactivate button on the administrator's own row, so the 409 is not the first thing they see.
 */
@Component({
  selector: 'app-employees',
  standalone: false,
  templateUrl: './employees.component.html',
  styleUrl: './employees.component.scss',
})
export class EmployeesComponent
  extends BaseListPagedComponent<ListEmployeesQueryDto, ListEmployeesRequest>
  implements OnInit
{
  private readonly api = inject(EmployeesApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly currentUser = inject(CurrentUserService);
  private readonly dialogHelper = inject(DialogHelperService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Column order of the mat-table (matColumnDef names in the template). */
  readonly displayedColumns = ['name', 'email', 'role', 'pharmacy', 'status', 'actions'];

  /** Options of the role filter, and the helper that turns a role into its translation key (used by the template). */
  readonly roles = USER_ROLES;
  readonly roleKey = roleTranslationKey;
  readonly UserRole = UserRole;

  /** Options of the pharmacy filter: the ACTIVE pharmacies (GET /api/pharmacies/lookup). */
  pharmacies: PharmacyLookupQueryDto[] = [];

  /** Text in the search box. request.search gets it only after the pause in typing (see ngOnInit). */
  searchText = '';

  /** Selected option of the status filter. */
  statusFilter: EmployeeStatusFilter = 'all';

  /** false until the first page arrives: the template shows the table skeleton instead of an empty table. */
  hasLoaded = false;

  private readonly searchChanges = new Subject<string>();
  private loadSubscription?: Subscription;

  constructor() {
    super();
    // BaseListPagedComponent reads paging from this.request (page 1, 10 rows); no filters = all employees
    this.request = new ListEmployeesRequest();
  }

  ngOnInit(): void {
    // Search while typing: wait for a short pause, then search with the trimmed text.
    this.searchChanges
      .pipe(
        map((text) => text.trim()),
        debounceTime(SEARCH_DEBOUNCE_MS),
        takeUntilDestroyed(this.destroyRef)
      )
      .subscribe((search) => this.applySearch(search));

    // Pharmacy options for the filter. If this request fails, errorLoggingInterceptor already shows the error and
    // the filter simply has no options; the list itself still works.
    this.pharmaciesApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((pharmacies) => (this.pharmacies = pharmacies));

    this.initList(); // → loadData() → loadPagedData()
  }

  protected loadPagedData(): void {
    // A newer load replaces one still running (fast typing, quick paging): unsubscribing cancels the older
    // HTTP request, so an older response can never overwrite the rows of a newer one.
    this.loadSubscription?.unsubscribe();
    this.startLoading();

    this.loadSubscription = this.api
      .list(this.request)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (page) => {
          // stopLoading() first: handlePageResult() may start another load (the page no longer exists)
          this.stopLoading();
          this.hasLoaded = true;
          this.handlePageResult(page);
        },
        // the template shows the message with a "Pokušaj ponovo" button
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** "Pokušaj ponovo" after a failed load. */
  retry(): void {
    this.loadPagedData();
  }

  /** true for the row of the logged-in administrator (userId comes from the decoded JWT, see AuthFacadeService). */
  isMe(employee: ListEmployeesQueryDto): boolean {
    return employee.id === this.currentUser.snapshot?.userId;
  }

  // === Filters ===

  /** true when any filter is set; the empty state then offers "clear filters" instead of "add". */
  get hasFilters(): boolean {
    return (
      !!this.request.search ||
      this.request.role != null ||
      this.request.pharmacyId != null ||
      this.request.isActive != null
    );
  }

  /** (ngModelChange) of the search box. */
  onSearchInput(text: string): void {
    this.searchText = text;
    this.searchChanges.next(text);
  }

  /** The "x" in the search box. */
  clearSearch(): void {
    this.searchText = '';
    // also restart the debounce with '', so a search typed just before the click cannot arrive later
    this.searchChanges.next('');
    this.applySearch('');
  }

  private applySearch(search: string): void {
    // same text as the current filter (e.g. only a space was added) → nothing to reload
    if ((this.request.search ?? '') === search) {
      return;
    }
    this.request.search = search || null; // buildHttpParams leaves null out of the URL
    this.reloadFromFirstPage();
  }

  /** (selectionChange) of the role filter; null = "all roles". */
  onRoleChange(role: UserRole | null): void {
    this.request.role = role;
    this.reloadFromFirstPage();
  }

  /** (selectionChange) of the pharmacy filter; null = "all pharmacies". */
  onPharmacyChange(pharmacyId: number | null): void {
    this.request.pharmacyId = pharmacyId;
    this.reloadFromFirstPage();
  }

  /** (selectionChange) of the status filter. */
  onStatusChange(status: EmployeeStatusFilter): void {
    this.statusFilter = status;
    // 'all' → null (the backend applies no filter), otherwise true / false
    this.request.isActive = status === 'all' ? null : status === 'active';
    this.reloadFromFirstPage();
  }

  /** Button in the "no results" empty state: removes every filter at once. */
  clearFilters(): void {
    this.searchText = '';
    this.searchChanges.next('');
    this.statusFilter = 'all';
    this.request.search = null;
    this.request.role = null;
    this.request.pharmacyId = null;
    this.request.isActive = null;
    this.reloadFromFirstPage();
  }

  /** A changed filter starts on the first page (page 3 of the old result may not exist in the new one). */
  private reloadFromFirstPage(): void {
    this.request.paging.page = 1;
    this.loadPagedData();
  }

  // === Activate / deactivate ===

  /**
   * Confirm modal first (DialogHelperService.confirmAction, the shared modal from #5), then the API call.
   * Deactivation gets the red ("warn") button: the employee is logged out and can no longer log in.
   */
  onToggleActive(employee: ListEmployeesQueryDto): void {
    const deactivate = employee.isActive;
    const keys = deactivate ? 'EMPLOYEES.DEACTIVATE' : 'EMPLOYEES.ACTIVATE';
    const params = { name: `${employee.firstname} ${employee.lastname}` };

    this.dialogHelper
      .confirmAction(`${keys}.TITLE`, `${keys}.MESSAGE`, `${keys}.CONFIRM`, params, deactivate ? 'warn' : 'primary')
      .subscribe((confirmed) => {
        if (!confirmed) {
          return;
        }

        const request$: Observable<void> = deactivate
          ? this.api.deactivate(employee.id)
          : this.api.activate(employee.id);

        request$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
          next: () => {
            this.toaster.success(this.translate.instant(`${keys}.SUCCESS`, params));
            this.loadPagedData(); // the badge changes; with a status filter the row may leave the page
          },
          error: (err: HttpErrorResponse) => {
            // 403 already got its snackbar from errorLoggingInterceptor. A 409 carries the backend's message,
            // e.g. "the pharmacy already has an active manager" or "you cannot deactivate your own account".
            if (err.status !== 403) {
              this.toaster.error(getErrorMessage(err, this.translate));
            }
            this.loadPagedData();
          },
        });
      });
  }
}
