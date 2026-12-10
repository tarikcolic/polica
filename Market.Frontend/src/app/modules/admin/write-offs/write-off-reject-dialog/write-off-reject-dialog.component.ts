import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslateService } from '@ngx-translate/core';
import { ListWriteOffsQueryDto } from '../../../../api-services/write-offs/write-offs-api.model';
import { WriteOffsApiService } from '../../../../api-services/write-offs/write-offs-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { requiredTrimmed } from '../../transfers/transfer-constraints';
import { WRITE_OFF_CONSTRAINTS } from '../write-off-constraints';

/** Typed form: one control, named as the API field, so applyServerErrors puts a 400 under it. */
interface RejectForm {
  rejectionNote: FormControl<string>;
}

/**
 * Polica (#20): the "Odbij otpis" modal (issue #20: "rejection needs a note"). The same dialog as the transfer reject
 * dialog (#18): what is being rejected, a required note, a red confirm button. save() sends
 * POST /api/write-offs/{id}/reject and closes with true, so the list shows the snackbar and reloads. A 400 lands under
 * the field; anything else (403, 409 when it was decided meanwhile) in the banner.
 */
@Component({
  selector: 'app-write-off-reject-dialog',
  standalone: false,
  templateUrl: './write-off-reject-dialog.component.html',
  styleUrl: './write-off-reject-dialog.component.scss',
})
export class WriteOffRejectDialogComponent extends BaseFormComponent<never, FormGroup<RejectForm>> implements OnInit {
  private readonly api = inject(WriteOffsApiService);
  private readonly dialogRef = inject<MatDialogRef<WriteOffRejectDialogComponent, boolean>>(MatDialogRef);
  /** The row being rejected: shown at the top, so the manager sees what they refuse. */
  protected readonly data = inject<ListWriteOffsQueryDto>(MAT_DIALOG_DATA);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly maxLength = WRITE_OFF_CONSTRAINTS.rejectionNoteMaxLength;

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
      return;
    }

    this.startLoading();
    this.api
      .reject(this.data.id, { rejectionNote: this.form.controls.rejectionNote.value.trim() })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.dialogRef.close(true),
        error: (err: HttpErrorResponse) => {
          const message = applyServerErrors(this.form, err, this.translate);
          const shownUnderField = this.form.controls.rejectionNote.hasError('server');
          this.stopLoading(shownUnderField ? undefined : message);
        },
      });
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }
}
