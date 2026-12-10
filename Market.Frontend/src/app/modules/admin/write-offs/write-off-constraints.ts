/**
 * Polica (#20): limits of a write-off, the same numbers as the backend's WriteOffEntity.Constraints (validators and the
 * nvarchar(500) columns). The propose dialog (note) and the reject dialog (rejection note) use them as a validator and
 * as the textarea's maxlength; the backend checks them again, because the API can be called without this UI.
 */
export const WRITE_OFF_CONSTRAINTS = {
  noteMaxLength: 500,
  rejectionNoteMaxLength: 500,
} as const;
