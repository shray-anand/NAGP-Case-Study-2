// A form's shared state (FR-036): each field's 400 errors, the form's message, and whether it is
// sending. A form class extends it with its fields and its submit.
import { fieldError, formErrors } from './forms.ts';
import type { FormError } from './types.ts';

/** The errors and sending state of one form, named by `labels` in field order. */
export class FormState<F extends string> {
  fieldErrors = $state<Record<string, string[]>>({});
  message = $state<string | null>(null);
  submitting = $state(false);
  readonly #labels: Record<F, string>;

  constructor(labels: Record<F, string>) {
    this.#labels = labels;
  }

  /** The errors for tp-form-layout's summary. */
  get errors(): FormError[] {
    return formErrors(this.fieldErrors, this.#labels);
  }

  /** One field's error text, or null. */
  errorOf(field: F): string | null {
    return fieldError(this.fieldErrors, field);
  }

  /** Sends once at a time: clears the errors, runs `action`, and hands a failure to `fail`. */
  protected async send(action: () => Promise<void>, fail: (error: unknown) => void): Promise<void> {
    if (this.submitting) {
      return;
    }
    this.submitting = true;
    this.fieldErrors = {};
    this.message = null;
    try {
      await action();
    } catch (error) {
      fail(error);
    } finally {
      this.submitting = false;
    }
  }
}
