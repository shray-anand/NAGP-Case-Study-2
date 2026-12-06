// One habit's logging from the week ribbon (data-model.md section 3, FR-012): no optimistic
// update, a 503 keeps the status and offers Retry, a 409 shows the reason and reloads the habit.
// It starts no watch: the page's state class does that in `onLogged`.
import { trackingApi } from '#lib/api/tracking.ts';
import type { EntryStatus } from '#lib/api/types.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { ApiProblem, hasStatus, toMessage } from '#lib/core/errors.ts';
import { habitMessages } from '#lib/messages/habits.ts';
import type { DayLoggerOptions, LogAttempt } from './types.ts';

/** A habit's pending day, message and retry. */
export class DayLogger {
  /** The day being logged, or null. */
  pendingDay = $state<string | null>(null);
  /** The last log's failure, or null. */
  message = $state<string | null>(null);
  /** Whether Retry repeats the last log. */
  canRetry = $state(false);
  /** The last log that failed with a 503, which Retry repeats. */
  lastAttempt: LogAttempt | null = null;

  readonly #options: DayLoggerOptions;

  constructor(options: DayLoggerOptions) {
    this.#options = options;
  }

  /** Logs `day` as `status`; ignored while another log of this habit is pending. */
  async log(day: string, status: EntryStatus): Promise<void> {
    if (this.pendingDay !== null) {
      return;
    }
    this.pendingDay = day;
    this.message = null;
    this.canRetry = false;
    this.lastAttempt = null;
    try {
      this.#options.onLogged(await trackingApi.logActivity(this.#options.habitId, day, { status }));
    } catch (error) {
      this.#fail(error, { day, status });
    } finally {
      this.pendingDay = null;
    }
  }

  /** Repeats the log that failed with a 503. */
  async retry(): Promise<void> {
    if (this.lastAttempt) {
      await this.log(this.lastAttempt.day, this.lastAttempt.status);
    }
  }

  /** Records why a log failed. */
  #fail(error: unknown, attempt: LogAttempt): void {
    if (error instanceof ApiProblem && error.isUnavailable) {
      this.message = habitMessages.notSaved;
      this.canRetry = true;
      this.lastAttempt = attempt;
    } else if (hasStatus(error, HTTP_STATUS.conflict)) {
      this.message = error.detail;
      this.#options.reload(error.detail);
    } else {
      this.message = toMessage(error);
    }
  }
}
