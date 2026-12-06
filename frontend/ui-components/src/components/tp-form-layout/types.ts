// tp-form-layout's types (contracts/ui-components.md).

/** The number of field columns; 2 collapses to 1 on narrow screens. */
export type FormColumns = 1 | 2;

/** One field's errors in the summary, linked to the field by its id. */
export interface FormError {
  field: string;
  label: string;
  messages: readonly string[];
}
