import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ValidatorFn, Validators } from '@angular/forms';
import { TranslateService } from '@ngx-translate/core';
import { AppSettingsDto } from '../../../api-services/settings/settings-api.model';
import { SettingsApiService } from '../../../api-services/settings/settings-api.service';
import { BaseFormComponent } from '../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../core/forms/server-errors';
import { AppValidators, CrossFieldErrorStateMatcher } from '../../../core/forms/validators';
import { getErrorMessage } from '../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../core/services/toaster.service';
import { HasUnsavedChanges } from '../../shared/guards/unsaved-changes.guard';
import { SETTINGS_CONSTRAINTS } from './settings-constraints';

/** Typed form: control names = API field names (AppSettingsDto). null while a number field is empty. */
interface SettingsForm {
  expiryAlertFirstThresholdDays: FormControl<number | null>;
  expiryAlertSecondThresholdDays: FormControl<number | null>;
  minShelfLifeOnReceiptDays: FormControl<number | null>;
  transferSuggestionLookbackDays: FormControl<number | null>;
}

/**
 * Polica (#11): /admin/settings, the business settings of the chain (administrator only: route guard in
 * admin-routing-module.ts, "Admin" policy on PUT api/settings).
 *
 * Grouped in three sections, following the settings pattern of ui-patterns.com (related options together, each one
 * with a short explanation of its effect): expiry alerts (#16), goods receipt (#13), transfers (#17).
 *
 * Always an EDIT form (the single settings row always exists), built on BaseFormComponent:
 *   ngOnInit  builds the form, then initForm(true) → loadData() fills it from GET api/settings
 *   onSubmit  (BaseFormComponent) marks all fields touched and calls save() only if the form is valid
 *   save      PUT api/settings; success → snackbar and the form becomes "clean" again; the page stays open
 *
 * The rule "second threshold below the first" compares two fields, so it is a GROUP validator
 * (AppValidators.numberLessThan); secondThresholdMatcher shows its error under the second field.
 */
@Component({
  selector: 'app-admin-settings',
  standalone: false,
  templateUrl: './admin-settings.component.html',
  styleUrl: './admin-settings.component.scss',
})
export class AdminSettingsComponent
  extends BaseFormComponent<AppSettingsDto, FormGroup<SettingsForm>>
  implements OnInit, HasUnsavedChanges
{
  private readonly api = inject(SettingsApiService);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly limits = SETTINGS_CONSTRAINTS;

  /**
   * Material shows mat-error only when the control itself is invalid. The "not below the first threshold" error is on
   * the GROUP, so this matcher also puts the second field in the error state when the group has that error.
   */
  protected readonly secondThresholdMatcher = new CrossFieldErrorStateMatcher('numberNotLess');

  /** true while PUT runs (isLoading is also true while the settings load). */
  get isSaving(): boolean {
    return this.isLoading && !!this.model;
  }

  ngOnInit(): void {
    this.form = new FormGroup<SettingsForm>(
      {
        expiryAlertFirstThresholdDays: new FormControl<number | null>(null, {
          validators: daysValidators(this.limits.expiryAlertFirstThresholdMaxDays),
        }),
        // max = the first threshold's max; "below the first threshold" is the group validator below
        expiryAlertSecondThresholdDays: new FormControl<number | null>(null, {
          validators: daysValidators(this.limits.expiryAlertFirstThresholdMaxDays),
        }),
        minShelfLifeOnReceiptDays: new FormControl<number | null>(null, {
          validators: daysValidators(this.limits.minShelfLifeOnReceiptMaxDays),
        }),
        transferSuggestionLookbackDays: new FormControl<number | null>(null, {
          validators: daysValidators(this.limits.transferSuggestionLookbackMaxDays),
        }),
      },
      {
        // the same rule as UpdateAppSettingsCommandValidator (and the CHECK constraint in the database)
        validators: AppValidators.numberLessThan('expiryAlertSecondThresholdDays', 'expiryAlertFirstThresholdDays'),
      }
    );

    // always edit mode: there is exactly one settings row to load
    this.initForm(true);
  }

  /** Fills the form with the saved settings. */
  protected loadData(): void {
    this.startLoading();

    this.api
      .get()
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (settings) => {
          this.applySettings(settings);
          this.stopLoading();
        },
        // e.g. the API is not running; the template shows the message with "Pokušaj ponovo"
        error: (err: HttpErrorResponse) => this.stopLoading(getErrorMessage(err, this.translate)),
      });
  }

  /** "Pokušaj ponovo" after a failed load. */
  retry(): void {
    this.loadData();
  }

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first save is still running
    }

    // The "!" values are not null here: Validators.required passed (onSubmit checks form.valid first).
    const value = this.form.getRawValue();
    const settings: AppSettingsDto = {
      expiryAlertFirstThresholdDays: value.expiryAlertFirstThresholdDays!,
      expiryAlertSecondThresholdDays: value.expiryAlertSecondThresholdDays!,
      minShelfLifeOnReceiptDays: value.minShelfLifeOnReceiptDays!,
      transferSuggestionLookbackDays: value.transferSuggestionLookbackDays!,
    };

    this.startLoading();
    this.api
      .update(settings)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.stopLoading();
          // the saved values are the new starting point: the form is "clean" again, so the unsaved-changes guard
          // does not ask when the administrator leaves the page now
          this.applySettings(settings);
          this.toaster.success(this.translate.instant('ADMIN_SETTINGS.SAVED'));
        },
        error: (err: HttpErrorResponse) => {
          const message = applyServerErrors(this.form, err, this.translate);
          // a message that landed under a field is not repeated in the banner above the form
          const shownUnderField = Object.values(this.form.controls).some((c) => c.hasError('server'));
          this.stopLoading(shownUnderField ? undefined : message);
        },
      });
  }

  /** "Poništi izmjene": back to the last saved values, without a request. */
  discardChanges(): void {
    if (this.model) {
      this.applySettings(this.model);
    }
  }

  /** Used by unsavedChangesGuard (canDeactivate on the route). */
  hasUnsavedChanges(): boolean {
    return this.form.dirty;
  }

  /** Remembers the values as the saved state and shows them in a pristine, untouched form. */
  private applySettings(settings: AppSettingsDto): void {
    this.model = settings;
    this.form.reset({ ...settings });
  }
}

/** Every setting is a whole number of days, at least 1, at most `max`. */
function daysValidators(max: number): ValidatorFn[] {
  return [
    Validators.required,
    Validators.min(SETTINGS_CONSTRAINTS.minDays),
    Validators.max(max),
    AppValidators.integer,
  ];
}
