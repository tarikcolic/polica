/**
 * Polica (#15): limits of a dispense, the same numbers as the backend's DispenseEntity.Constraints (used by
 * CreateDispenseCommandValidator / DispenseLinesValidator and the database: column size, CHECK constraints).
 *
 * The form uses them as validators (message under the field) and as input attributes (maxlength, min, max). The
 * backend checks the same rules again, because the API can be called without this UI.
 */
export const DISPENSE_CONSTRAINTS = {
  prescriptionNumberMaxLength: 50,
  /** most lines (medications) in one dispense; the "Add line" button is disabled at this count */
  maxLines: 50,
  /** CHECK (Quantity > 0) on DispenseItems */
  quantityMin: 1,
  quantityMax: 1_000,
} as const;
