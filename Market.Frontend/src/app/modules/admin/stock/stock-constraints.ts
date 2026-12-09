/**
 * Polica (#14): limits of a stock item, the same numbers as the backend's StockItemEntity.Constraints (used by
 * UpdateShelfLocationCommandValidator and the database column nvarchar(50)).
 *
 * The shelf location dialog uses them as a validator (message under the field) and as the input's maxlength. The
 * backend checks the same rule again, because the API can be called without this UI.
 */
export const STOCK_CONSTRAINTS = {
  shelfLocationMaxLength: 50,
} as const;
