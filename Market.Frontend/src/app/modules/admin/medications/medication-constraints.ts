/**
 * Polica (#10): field limits and patterns of a medication, the same as the backend's MedicationEntity.Constraints and
 * MedicationFieldsValidator (and the database column sizes and CHECK constraints).
 *
 * The form uses them twice: as validators (message under the field) and as the input's maxlength/min attributes.
 * The backend checks the same rules again, because the API can be called without this UI.
 */
export const MEDICATION_CONSTRAINTS = {
  nameMaxLength: 150,
  atcCodeLength: 7,
  strengthMaxLength: 50,
  /**
   * ATC level 5: letter, 2 digits, 2 letters, 2 digits, e.g. N02BE01. Either letter case here (the field shows and
   * sends uppercase); the backend uppercases before testing the same pattern.
   */
  atcCodePattern: /^[A-Za-z][0-9]{2}[A-Za-z]{2}[0-9]{2}$/,
  /** CHECK (PackSize > 0) */
  packSizeMin: 1,
  /** CHECK (MinStockLevel >= 0) */
  minStockLevelMin: 0,
} as const;
