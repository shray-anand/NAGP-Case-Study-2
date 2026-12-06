// A form's field errors for tp-form-layout's summary and each tp-form-field (specs/002 FR-036): a
// 400's errors keyed by API field name, which is also the field's control id.
import type { FormError } from './types.ts';

/** The fields with errors, in `labels` order, each named by its label. */
export function formErrors(errors: Record<string, readonly string[]>, labels: Record<string, string>): FormError[] {
  return Object.entries(labels)
    .map(([field, label]) => ({ field, label, messages: errors[field] ?? [] }))
    .filter((error) => error.messages.length > 0);
}

/** One field's errors as the text under it, or null. */
export function fieldError(errors: Record<string, readonly string[]>, field: string): string | null {
  const messages = errors[field] ?? [];
  return messages.length > 0 ? messages.join(' ') : null;
}
