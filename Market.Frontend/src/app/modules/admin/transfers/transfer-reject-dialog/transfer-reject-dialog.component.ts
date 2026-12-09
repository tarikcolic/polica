import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslateService } from '@ngx-translate/core';
import { ListStockTransfersQueryDto } from '../../../../api-services/transfers/transfers-api.model';
import { TransfersApiService } from '../../../../api-services/transfers/transfers-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { requiredTrimmed, TRANSFER_CONSTRAINTS } from '../transfer-constraints';

/** Typed form: one control, named as the API field, so applyServerErrors puts a 400 under it. */
interface RejectForm {
  rejectionNote: FormControl<string>;
}

/**
 * Polica (#18): the "Odbij transfer" modal (issue #18: "approve/reject through the confirm modal; rejection note required
 * on reject"). The shared confirm modal (FitConfirmDialogComponent) has no text field, so rejecting gets this small
 * dialog with the same look: what is being rejected, a required note, and a red confirm button.
 *
 * Built like the shelf location dialog (#14) on BaseFormComponent: onSubmit (base class) marks the field touched and
 * calls save() only when it is valid; save() sends POST /api/transfers/{id}/reject and closes the dialog with true, so
 * the list shows the snackbar and reloads. A 400 (empty note) lands under the field; anything else (403, 409 when the
 * source cancelled meanwhile) in the banner above it.
 */
@Component({
  selector: 'app-transfer-reject-dialog',
  standalone: false,
  templateUrl: './transfer-reject-dialog.component.html',
  styleUrl: './transfer-reject-dialog.component.scss',
})
export class TransferRejectDialogComponent extends BaseFormComponent<never, FormGroup<RejectForm>> implements OnInit {
  private readonly api = inject(TransfersApiService);
  private readonly dialogRef = inject<MatDialogRef<TransferRejectDialogComponent, boolean>>(MatDialogRef);
  /** The row being rejected: shown at the top, so the manager sees what they refuse. */
  protected readonly data = inject<ListStockTransfersQueryDto>(MAT_DIALOG_DATA);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly maxLength = TRANSFER_CONSTRAINTS.rejectionNoteMaxLength;

  ngOnInit(): void {
    this.form = new FormGroup<RejectForm>({
      // requiredTrimmed: "   " is not a note (the backend trims and refuses it too)
      rejectionNote: new FormControl('', {
        nonNullable: true,
        validators: [requiredTrimmed, Validators.maxLength(this.maxLength)],
      }),
    });

    this.initForm(false);
  }

  /** Nothing to load: the row came with the dialog data. Required by BaseFormComponent. */
  protected loadData(): void {}

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first request is still running
    }

    this.startLoading();
    this.api
      .reject(this.data.id, { rejectionNote: this.form.controls.rejectionNote.value.trim() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.dialogRef.close(true),
        error: (err: HttpErrorResponse) => {
          const message = applyServerErrors(this.form, err, this.translate);
          // a message that landed under the field is not repeated in the banner
          const shownUnderField = this.form.controls.rejectionNote.hasError('server');
          this.stopLoading(shownUnderField ? undefined : message);
        },
      });
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }
}
