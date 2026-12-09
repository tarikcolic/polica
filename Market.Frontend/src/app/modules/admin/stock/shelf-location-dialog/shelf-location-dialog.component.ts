import { Component, DestroyRef, inject, OnInit } from '@angular/core';
import { HttpErrorResponse } from '@angular/common/http';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslateService } from '@ngx-translate/core';
import { StockApiService } from '../../../../api-services/stock/stock-api.service';
import { BaseFormComponent } from '../../../../core/components/base-classes/base-form-component';
import { applyServerErrors } from '../../../../core/forms/server-errors';
import { STOCK_CONSTRAINTS } from '../stock-constraints';

/** What the batch list passes to the dialog: the row being edited and its current location. */
export interface ShelfLocationDialogData {
  stockItemId: number;
  /** "Paracetamol 500 mg", shown in the dialog so the user sees which row they edit */
  medication: string;
  lotNumber: string;
  shelfLocation: string | null;
}

/** Typed form: one control, named as the API field, so applyServerErrors puts a 400 under it. */
interface ShelfLocationForm {
  shelfLocation: FormControl<string>;
}

/**
 * Polica (#14): the "Uredi lokaciju" dialog of the stock overview (issue #14: "Edit ShelfLocation (dialog)").
 * Opened by StockBatchesComponent.onEditShelfLocation for a manager or pharmacist.
 *
 * Built like the code list dialogs (#6) on BaseFormComponent: onSubmit (base class) marks the field touched and calls
 * save() only when it is valid; save() sends PUT /api/stock/{id}/shelf-location and closes the dialog with true, so the
 * list shows the snackbar and reloads. A 400 from the server (text too long) lands under the field; anything else
 * (403, 404, 409 when someone changed the row meanwhile) in the banner above it.
 * An empty field is allowed: it CLEARS the location (sent as null).
 */
@Component({
  selector: 'app-shelf-location-dialog',
  standalone: false,
  templateUrl: './shelf-location-dialog.component.html',
  styleUrl: './shelf-location-dialog.component.scss',
})
export class ShelfLocationDialogComponent
  extends BaseFormComponent<never, FormGroup<ShelfLocationForm>>
  implements OnInit
{
  private readonly api = inject(StockApiService);
  private readonly dialogRef = inject<MatDialogRef<ShelfLocationDialogComponent, boolean>>(MatDialogRef);
  protected readonly data = inject<ShelfLocationDialogData>(MAT_DIALOG_DATA);
  private readonly translate = inject(TranslateService);
  private readonly destroyRef = inject(DestroyRef);

  protected readonly maxLength = STOCK_CONSTRAINTS.shelfLocationMaxLength;

  ngOnInit(): void {
    this.form = new FormGroup<ShelfLocationForm>({
      shelfLocation: new FormControl(this.data.shelfLocation ?? '', {
        nonNullable: true,
        validators: [Validators.maxLength(this.maxLength)],
      }),
    });

    // Not an "edit mode" in the BaseFormComponent sense: the current value came with the dialog data, nothing to load.
    this.initForm(false);
  }

  /** Nothing to load (see ngOnInit); required by BaseFormComponent. */
  protected loadData(): void {}

  protected save(): void {
    if (this.isLoading) {
      return; // a second Enter while the first save is still running
    }

    // trimmed; an empty field clears the location (null). The backend trims again (StockItemEntity.SetShelfLocation).
    const shelfLocation = this.form.controls.shelfLocation.value.trim() || null;

    this.startLoading();
    this.api
      .updateShelfLocation(this.data.stockItemId, { shelfLocation })
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: () => this.dialogRef.close(true),
        error: (err: HttpErrorResponse) => {
          const message = applyServerErrors(this.form, err, this.translate);
          // a message that landed under the field is not repeated in the banner
          const shownUnderField = this.form.controls.shelfLocation.hasError('server');
          this.stopLoading(shownUnderField ? undefined : message);
        },
      });
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }
}
