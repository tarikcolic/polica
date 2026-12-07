/**
 * Polica (#9): field limits and patterns of a supplier, the same as the backend's SupplierEntity.Constraints and the
 * patterns in SupplierFieldsValidator (and the database column sizes).
 *
 * The form uses them twice: as validators (message under the field) and as the input's maxlength attribute (the
 * browser stops typing at the limit). The backend checks the same rules again, because the API can be called
 * without this UI.
 */
export const SUPPLIER_CONSTRAINTS = {
  nameMaxLength: 150,
  /** a JIB has exactly this many digits */
  taxNumberLength: 13,
  emailMaxLength: 200,
  phoneMaxLength: 30,
  addressMaxLength: 200,
  /** exactly 13 digits, nothing else (SupplierFieldsValidator.TaxNumberPattern) */
  taxNumberPattern: /^[0-9]{13}$/,
  /** digits, spaces and + - / ( ), the same rule as the pharmacy phone */
  phonePattern: /^[0-9+()/ -]+$/,
} as const;
