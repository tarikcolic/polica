/**
 * Polica (#12): limits of a purchase order, the same numbers as the backend's PurchaseOrderEntity.Constraints (used
 * by PurchaseOrderFieldsValidator and the database: column size, CHECK constraints).
 *
 * The form uses them as validators (message under the field) and as input attributes (maxlength, min, max). The
 * backend checks the same rules again, because the API can be called without this UI.
 */
export const PURCHASE_ORDER_CONSTRAINTS = {
  noteMaxLength: 500,
  /** most lines in one order; the "Add line" button is disabled at this count */
  maxLines: 100,
  /** CHECK (OrderedQuantity > 0) */
  quantityMin: 1,
  quantityMax: 100_000,
} as const;
