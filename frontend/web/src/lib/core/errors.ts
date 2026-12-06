// The one way an error becomes text (FR-024, conventions rule 10): ApiProblem, the failed-call
// error the API client throws, and toMessage, which every page and state class uses.
import { commonMessages } from '#lib/messages/common.ts';
import { GENERIC_ERROR, HTTP_STATUS } from './constants.ts';
import type { ProblemFields } from './types.ts';

/** A failed API call. `detail` is safe to show; `fieldErrors` come from a 400 ValidationProblem. */
export class ApiProblem extends Error implements ProblemFields {
  readonly status: number;
  readonly detail: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly correlationId: string | null;

  constructor(
    status: number,
    detail: string,
    fieldErrors: Record<string, string[]> = {},
    correlationId: string | null = null,
  ) {
    super(detail);
    this.name = 'ApiProblem';
    this.status = status;
    this.detail = detail;
    this.fieldErrors = fieldErrors;
    this.correlationId = correlationId;
  }

  /** Whether a service couldn't be reached in time and nothing was saved (503, FR-031): the user may retry. */
  get isUnavailable(): boolean {
    return this.status === HTTP_STATUS.unavailable;
  }

  /** The message to show: the detail, plus the correlation ID for unexpected failures. */
  get displayMessage(): string {
    return this.detail === GENERIC_ERROR && this.correlationId
      ? commonMessages.withReference(GENERIC_ERROR, this.correlationId)
      : this.detail;
  }
}

/** The text for any error: an ApiProblem's display message, otherwise the generic error. */
export function toMessage(error: unknown): string {
  return error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
}

/** Whether `error` is an ApiProblem with `status`. */
export function hasStatus(error: unknown, status: number): error is ApiProblem {
  return error instanceof ApiProblem && error.status === status;
}

/** The text for an error in one row's action: a 400's field messages, else as `toMessage`. */
export function toRowMessage(error: unknown): string {
  if (hasStatus(error, HTTP_STATUS.badRequest)) {
    return Object.values(error.fieldErrors).flat().join(' ') || error.detail;
  }
  return toMessage(error);
}
