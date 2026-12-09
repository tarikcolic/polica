import { Component, inject } from '@angular/core';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { DispenseType, PreviewDispenseQueryDto } from '../../../../api-services/dispenses/dispenses-api.model';
import { dispenseTypeLook } from '../dispense-type';

/** What the form passes to the dialog: the server's allocation preview and the header the user filled in. */
export interface DispenseConfirmDialogData {
  preview: PreviewDispenseQueryDto;
  type: DispenseType;
  prescriptionNumber: string | null;
}

/**
 * Polica (#15): the confirm modal of a dispense, with the allocation PREVIEW (issue #15: "preview of which lots will be
 * used before confirming; confirm modal").
 *
 * Opened by DispenseNewComponent after POST /api/dispenses/preview, only when every line is covered. It shows, per
 * line, the lots the FEFO allocator picked (earliest expiry first), with expiry date, shelf location and packs, so the
 * pharmacist knows which boxes to take from the shelf. It changes nothing itself: "Potvrdi" closes it with true and the
 * form then sends POST /api/dispenses, which allocates AGAIN on fresh data (another pharmacist may have dispensed in the
 * meantime; that case comes back as 409 or as a 400 on the line).
 * The confirm button is also disabled when a line is not covered, as a guard; the form does not open the dialog then.
 */
@Component({
  selector: 'app-dispense-confirm-dialog',
  standalone: false,
  templateUrl: './dispense-confirm-dialog.component.html',
  styleUrl: './dispense-confirm-dialog.component.scss',
})
export class DispenseConfirmDialogComponent {
  protected readonly data = inject<DispenseConfirmDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject<MatDialogRef<DispenseConfirmDialogComponent, boolean>>(MatDialogRef);

  protected readonly typeLook = dispenseTypeLook(this.data.type);

  /** Columns of each line's lot table. */
  readonly columns = ['lot', 'expiryDate', 'shelfLocation', 'quantity'];

  /** Total packs over all lines, for the summary line. */
  get totalPacks(): number {
    return this.data.preview.lines.reduce((sum, line) => sum + line.requestedQuantity, 0);
  }

  onConfirm(): void {
    this.dialogRef.close(true);
  }

  onCancel(): void {
    this.dialogRef.close(false);
  }
}
