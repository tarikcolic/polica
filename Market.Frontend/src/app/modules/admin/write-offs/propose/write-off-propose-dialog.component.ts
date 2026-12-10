import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslateService } from '@ngx-translate/core';
import { forkJoin } from 'rxjs';
import { WriteOffReasonLookupQueryDto } from '../../../../api-services/write-off-reasons/write-off-reasons-api.model';
import { WriteOffReasonsApiService } from '../../../../api-services/write-off-reasons/write-off-reasons-api.service';
import { GetWriteOffSourceQueryDto } from '../../../../api-services/write-offs/write-offs-api.model';
import { WriteOffsApiService } from '../../../../api-services/write-offs/write-offs-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { getErrorMessage } from '../../../../core/interceptors/error-logging-interceptor.service';
import { ToasterService } from '../../../../core/services/toaster.service';
import { requiredTrimmed } from '../../transfers/transfer-constraints';
import { WRITE_OFF_CONSTRAINTS } from '../write-off-constraints';

/** What the opening screen passes: only the stock item; the dialog loads the rest itself. */
export interface WriteOffProposeDialogData {
  stockItemId: number;
}

/** Typed form; the control names are the API's field names, so applyServerErrors puts a 400 under the right field. */
interface ProposeForm {
  writeOffReasonId: FormControl<number | null>;
  quantity: FormControl<number | null>;
  note: FormControl<string>;
}

/**
 * Polica (#20): the "Predloži otpis" dialog (issue #20: "Propose write-off from the alert list (#16) and the stock
 * overview (#14)"). A pharmacist or manager picks a reason, the number of packs and (when the reason needs one) a note;
 * the proposal then waits for the manager's approval on /admin/write-offs.
 *
 * What it shows first (GET /api/write-offs/source/{id}): the batch, packs on the shelf, packs already in other pending
 * proposals and how many are still available. The quantity's maximum is that available number, the same rule the API
 * enforces (issue #20: "two pending proposals must not add up to more than the shelf holds"). The estimated loss uses
 * today's average cost; the real loss is valued when the manager approves.
 *
 * The note is required only for a reason with requiresNote (e.g. "Ostalo"): the validator is switched on and off when
 * the reason changes. Built on BaseFormComponent like the reject dialogs: onSubmit validates, save() posts, a 400 lands
 * under its field and anything else (403, 409) in the banner. On success the dialog shows the snackbar itself (both
 * screens that open it would show the same one) and closes with true.
 */
@Component({
  selector: 'app-write-off-propose-dialog',
  standalone: false,
  templateUrl: './write-off-propose-dialog.component.html',
  styleUrl: './write-off-propose-dialog.component.scss',
})
export class WriteOffProposeDialogComponent
  extends BaseFormComponent<never, FormGroup<ProposeForm>>
  implements OnInit
{
  private readonly api = inject(WriteOffsApiService);
  private readonly reasonsApi = inject(WriteOffReasonsApiService);
  private readonly dialogRef = inject<MatDialogRef<WriteOffProposeDialogComponent, boolean>>(MatDialogRef);
  private readonly data = inject<WriteOffProposeDialogData>(MAT_DIALOG_DATA);
  private readonly toaster = inject(ToasterService);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly noteMaxLength = WRITE_OFF_CONSTRAINTS.noteMaxLength;

  /** The batch and its quantities; null while loading (the template shows a spinner). */
  source: GetWriteOffSourceQueryDto | null = null;

  /** The reasons of the code list (#6) for the dropdown. */
  reasons: WriteOffReasonLookupQueryDto[] = [];

  /** An error while loading the batch (e.g. 403): shown instead of the form. */
  loadError: string | null = null;

  ngOnInit(): void {
    this.form = new FormGroup<ProposeForm>({
      writeOffReasonId: new FormControl<number | null>(null, { validators: [Validators.required] }),
      // min 1 here; the max is set when the source arrives (it depends on the batch)
      quantity: new FormControl<number | null>(null, { validators: [Validators.required, Validators.min(1)] }),
      note: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(this.noteMaxLength)] }),
    });

    // Issue #20: "reason with RequiresNote → Note required". The required validator follows the chosen reason.
    this.form.controls.writeOffReasonId.valueChanges
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.updateNoteValidators());

    this.loadData();
  }

  /** The chosen reason (for the note hint), or undefined. */
  get selectedReason(): WriteOffReasonLookupQueryDto | undefined {
    return this.reasons.find((x) => x.id === this.form.controls.writeOffReasonId.value);
  }

  /** Quantity × today's average cost, while the quantity is valid; null otherwise (only an estimate). */
  get estimatedLoss(): number | null {
    const quantity = this.form.controls.quantity.value;
    return this.source && quantity && quantity > 0 ? quantity * this.source.averageUnitCost : null;
  }

  /** The batch and the reasons in parallel; the dialog shows the form once both are here. */
  protected loadData(): void {
    this.startLoading();
    forkJoin({ source: this.api.source(this.data.stockItemId), reasons: this.reasonsApi.lookup() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ source, reasons }) => {
          this.source = source;
          this.reasons = reasons;
          // the form's maximum = the API's rule (shelf minus other pending proposals)
          this.form.controls.quantity.addValidators(Validators.max(source.availableQuantity));
          this.form.controls.quantity.updateValueAndValidity();
          this.stopLoading();
        },
        error: (err: HttpErrorResponse) => {
          this.stopLoading();
          this.loadError = getErrorMessage(err, this.translate);
        },
      });
  }

  protected save(): void {
    if (this.isLoading || !this.source) {
      return;
    }

    const value = this.form.getRawValue();
    const note = value.note.trim();

    this.startLoading();
    this.api
      .propose({
        stockItemId: this.source.stockItemId,
        writeOffReasonId: value.writeOffReasonId!,
        quantity: value.quantity!,
        note: note.length > 0 ? note : null,
      })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => {
          this.toaster.success(
            this.translate.instant('WRITE_OFFS.PROPOSE.SUCCESS', {
              quantity: value.quantity,
              lot: this.source!.lotNumber,
            })
          );
          this.dialogRef.close(true);
        },
        error: (err: HttpErrorResponse) => {
          const message = applyServerErrors(this.form, err, this.translate);
          // a message that landed under a field is not repeated in the banner
          const shownUnderField = Object.values(this.form.controls).some((c) => c.hasError('server'));
          this.stopLoading(shownUnderField ? undefined : message);
        },
      });
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }

  /** Note required (trimmed) for a reason with requiresNote; optional otherwise. Max length always. */
  private updateNoteValidators(): void {
    const note = this.form.controls.note;
    note.setValidators(
      this.selectedReason?.requiresNote
        ? [requiredTrimmed, Validators.maxLength(this.noteMaxLength)]
        : [Validators.maxLength(this.noteMaxLength)]
    );
    note.updateValueAndValidity();
  }
}
