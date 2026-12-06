import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { ActivatedRoute, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { Observable } from 'rxjs';
import {
  CreateEmployeeCommand,
  GetEmployeeByIdQueryDto,
  roleNeedsPharmacy,
  roleTranslationKey,
  UpdateEmployeeCommand,
  USER_ROLES,
  UserRole,
} from '../../../../api-services/employees/employees-api.model';
import { EmployeesApiService } from '../../../../api-services/employees/employees-api.service';
import { PharmacyLookupQueryDto } from '../../../../api-services/pharmacies/pharmacies-api.model';
import { PharmaciesApiService } from '../../../../api-services/pharmacies/pharmacies-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { AppValidators, PASSWORD_MIN_LENGTH } from '../../../../core/forms/validators';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { CurrentUserService } from '../../../../core/services/auth/current-user.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { USER_CONSTRAINTS } from '../../../account/user-constraints';
import { HasUnsavedChanges } from '../../../shared/guards/unsaved-changes.guard';

/** Typed form: form.controls.email.value is a string, not any. Control names = API field names. */
interface EmployeeForm {
  firstname: FormControl<string>;
  lastname: FormControl<string>;
  email: FormControl<string>;
  /** null until a role is chosen (Validators.required then fails) */
  role: FormControl<UserRole | null>;
  /** required only for a manager and a pharmacist; always null for an administrator (see applyRoleRules) */
  pharmacyId: FormControl<number | null>;
  /** initial password: required on create, unused (no validators, not sent) on edit */
  password: FormControl<string>;
}

/**
 * One option of the pharmacy dropdown: a pharmacy from the lookup (active), or the employee's CURRENT pharmacy when
 * it has been deactivated since (marked "inactive", so the field is not empty in edit mode).
 */
interface PharmacyOption extends PharmacyLookupQueryDto {
  inactive?: boolean;
}

/** Where the page returns to after Save or Cancel. */
const LIST_URL = '/admin/employees';

/**
 * Polica (#8): the create/edit PAGE of an employee, at /admin/employees/new and /admin/employees/{id}/edit
 * (employees-routing-module.ts). One component for both URLs: an ":id" in the route means edit mode.
 *
 * Built like PharmacyUpsertComponent (#7) on top of BaseFormComponent:
 *   ngOnInit  builds the form, wires the role → pharmacy rule, loads the pharmacy options, then initForm(isEdit)
 *             calls loadData() in edit mode
 *   onSubmit  (BaseFormComponent) marks all fields touched and calls save() only if the form is valid
 *   save      POST or PUT; success → snackbar and back to the list; a 400 puts the server's message under its field
 *             (applyServerErrors), e.g. a duplicate email or "this pharmacy already has an active manager"
 *
 * The role → pharmacy rule (issue #8) is checked in two places: here (applyRoleRules: the field is shown and
 * required only for a manager and a pharmacist, hidden and cleared for an administrator) so the user sees it at once,
 * and on the backend (EmployeeFieldsValidator), because the API can be called without this form.
 */
@Component({
  selector: 'app-employee-upsert',
  standalone: false,
  templateUrl: './employee-upsert.component.html',
  styleUrl: './employee-upsert.component.scss',
})
export class EmployeeUpsertComponent
  extends BaseFormComponent<GetEmployeeByIdQueryDto, FormGroup<EmployeeForm>>
  implements OnInit, HasUnsavedChanges
{
  private readonly api = inject(EmployeesApiService);
  private readonly pharmaciesApi = inject(PharmaciesApiService);
  private readonly currentUser = inject(CurrentUserService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  /** Same limits as the backend's MarketUserEntity.Constraints (shared with "My profile"). */
  protected readonly limits = USER_CONSTRAINTS;
  protected readonly passwordMinLength = PASSWORD_MIN_LENGTH;
  protected readonly roles = USER_ROLES;
  protected readonly roleKey = roleTranslationKey;

  /** Id from the route in edit mode, undefined in create mode. */
  employeeId?: number;

  /** Options of the pharmacy dropdown (see rebuildPharmacyOptions). */
  pharmacyOptions: PharmacyOption[] = [];

  /** Active pharmacies from GET /api/pharmacies/lookup; [] until they arrive. */
  private activePharmacies: PharmacyLookupQueryDto[] = [];

  /** Set after a successful save, so leaving the page right after it does not ask about unsaved changes. */
  private saved = false;

  /** true while POST/PUT runs (isLoading is also true while edit mode loads the employee). */
  get isSaving(): boolean {
    return this.isLoading && (!this.isEditMode || !!this.model);
  }

  /** The pharmacy field is shown (and required) only for a manager and a pharmacist. */
  get showPharmacy(): boolean {
    return roleNeedsPharmacy(this.form.controls.role.value);
  }

  /** true when the administrator edits their OWN account: the role is locked (the backend rejects a change too). */
  get isOwnAccount(): boolean {
    return this.isEditMode && this.employeeId === this.currentUser.snapshot?.userId;
  }

  ngOnInit(): void {
    const idParam = this.route.snapshot.paramMap.get('id');
    this.employeeId = idParam ? Number(idParam) : undefined;
    const isEdit = this.employeeId !== undefined;

    this.form = new FormGroup<EmployeeForm>({
      firstname: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.maxLength(this.limits.firstnameMaxLength)],
      }),
      lastname: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.maxLength(this.limits.lastnameMaxLength)],
      }),
      email: new FormControl('', {
        nonNullable: true,
        validators: [Validators.required, Validators.email, Validators.maxLength(this.limits.emailMaxLength)],
      }),
      role: new FormControl<UserRole | null>(null, { validators: [Validators.required] }),
      pharmacyId: new FormControl<number | null>(null),
      // AppValidators.password = the backend's PasswordRules.ValidPassword (8+ characters, a letter and a digit)
      password: new FormControl('', {
        nonNullable: true,
        validators: isEdit ? [] : [Validators.required, AppValidators.password],
      }),
    });

    // Every role change (by the user, or by reset() in edit mode) re-applies the role → pharmacy rule.
    this.form.controls.role.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((role) => this.applyRoleRules(role));

    // Pharmacy options (active pharmacies). Needed in both modes; may arrive before or after the employee.
    this.pharmaciesApi
      .lookup()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe((pharmacies) => {
        this.activePharmacies = pharmacies;
        this.rebuildPharmacyOptions();
      });

    this.initForm(isEdit);
  }

  /** Edit mode: fills the form with the current values. */
  protected loadData(): void {
    this.startLoading();

    this.api
      .getById(this.employeeId!)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (employee) => {
          this.model = employee;
          this.rebuildPharmacyOptions();
          // reset (not setValue): the form starts pristine and untouched, so no field is red and the
          // unsaved-changes guard does not ask until the user really changes something.
          // Setting "role" also runs applyRoleRules through valueChanges.
          this.form.reset({
            firstname: employee.firstname,
            lastname: employee.lastname,
            email: employee.email,
            role: employee.role,
            pharmacyId: employee.pharmacyId ?? null,
            password: '',
          });
          // Own account: the role cannot change (the backend answers 400 on "role" anyway). A disabled control is
          // still sent, because save() reads getRawValue().
          if (this.isOwnAccount) {
            this.form.controls.role.disable();
          }
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          // e.g. 404 for a wrong id in the URL: say why and go back to the list
          if (err.status !== 403) {
            this.toaster.error(getErrorMessage(err, this.translate));
          }
          this.router.navigate([LIST_URL]);
        },
      });
  }

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first save is still running
    }

    const value = this.form.getRawValue();
    const role = value.role!; // not null here: Validators.required passed

    // The fields PUT and POST have in common (UpdateEmployeeCommand).
    const command: UpdateEmployeeCommand = {
      firstname: value.firstname.trim(),
      lastname: value.lastname.trim(),
      // the backend stores it in lowercase too; sending it so keeps the snackbar and the list the same
      email: value.email.trim().toLowerCase(),
      role,
      // never a leftover pharmacy for an administrator (applyRoleRules also clears it)
      pharmacyId: roleNeedsPharmacy(role) ? value.pharmacyId : null,
    };

    // POST adds the initial password (no trim: spaces are part of a password). PUT has no password field, so the
    // password never travels when it is not needed.
    const request$: Observable<unknown> = this.isEditMode
      ? this.api.update(this.employeeId!, command)
      : this.api.create({ ...command, password: value.password } satisfies CreateEmployeeCommand);

    this.startLoading();
    request$.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: () => {
        this.saved = true;
        this.stopLoading();
        const key = this.isEditMode ? 'EMPLOYEES.UPDATED' : 'EMPLOYEES.CREATED';
        this.toaster.success(this.translate.instant(key, { name: `${command.firstname} ${command.lastname}` }));
        this.router.navigate([LIST_URL]);
      },
      error: (err: HttpErrorResponse) => {
        const message = applyServerErrors(this.form, err, this.translate);
        // a message that landed under a field is not repeated in the banner above the form;
        // the banner is for everything else (no network, 404, 409 from a database index, 500...)
        const shownUnderField = Object.values(this.form.controls).some((c) => c.hasError('server'));
        this.stopLoading(shownUnderField ? undefined : message);
      },
    });
  }

  onCancel(): void {
    // unsavedChangesGuard asks first if the form was changed
    this.router.navigate([LIST_URL]);
  }

  /** Used by unsavedChangesGuard (canDeactivate). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty && !this.saved;
  }

  /**
   * The role → pharmacy rule of issue #8, on the form:
   *  - manager / pharmacist → the pharmacy field is shown (template: showPharmacy) and required;
   *  - administrator (or no role yet) → the field is hidden, has no validators and is cleared, so a pharmacy picked
   *    for another role is never sent with an administrator.
   */
  private applyRoleRules(role: UserRole | null): void {
    const pharmacy = this.form.controls.pharmacyId;

    if (roleNeedsPharmacy(role)) {
      pharmacy.setValidators(Validators.required);
    } else {
      pharmacy.clearValidators();
      // emitEvent: false – nothing listens to pharmacyId changes; the value is simply cleared
      pharmacy.setValue(null, { emitEvent: false });
    }

    // the new validators count only after this
    pharmacy.updateValueAndValidity({ emitEvent: false });
  }

  /**
   * Options = the active pharmacies + (edit mode) the employee's current pharmacy if it is no longer active.
   * Without that extra option, mat-select would show an empty field for an employee of a deactivated pharmacy,
   * although the backend still has that pharmacy (and lets the admin keep it; only a NEW assignment must be active).
   * Called when either the lookup or the employee arrives, because they can come in any order.
   */
  private rebuildPharmacyOptions(): void {
    const options: PharmacyOption[] = [...this.activePharmacies];
    const current = this.model;

    if (
      current?.pharmacyId != null &&
      current.pharmacyCode &&
      !options.some((p) => p.id === current.pharmacyId)
    ) {
      options.push({
        id: current.pharmacyId,
        code: current.pharmacyCode,
        name: current.pharmacyName ?? '',
        inactive: current.pharmacyIsActive === false,
      });
    }

    this.pharmacyOptions = options;
  }
}
