// The create-challenge form (specs/005 US1, FR-001, FR-036): its fields, each field's 400 message,
// and a `today` error as the form's message. Unchosen or malformed values are sent as they are, so
// the service answers with each field's message.
import { challengeApi } from '#lib/api/challenge.ts';
import type { ActivityType, Challenge } from '#lib/api/types.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { fieldError, formErrors } from '#lib/core/forms.ts';
import type { FormError } from '#lib/core/types.ts';
import { adminMessages as m } from '#lib/messages/admin.ts';

/** The form's fields and outcome. */
export class ChallengeForm {
  readonly today: string;
  name = $state('');
  description = $state('');
  activityType = $state<ActivityType | ''>('');
  startDate = $state('');
  endDate = $state('');
  /** A number input's bound value: null while empty. */
  target = $state<number | null>(null);
  fieldErrors = $state<Record<string, string[]>>({});
  message = $state<string | null>(null);
  created = $state<string | null>(null);
  saving = $state(false);

  constructor(today: string) {
    this.today = today;
    this.startDate = today;
  }

  /** The errors for tp-form-layout's summary, in field order. */
  get errors(): FormError[] {
    return formErrors(this.fieldErrors, m.challengeLabels);
  }

  /** One field's error text, or null. */
  errorOf(field: keyof typeof m.challengeLabels): string | null {
    return fieldError(this.fieldErrors, field);
  }

  /** Sends the form; the created challenge, or null with the errors shown. */
  async submit(): Promise<Challenge | null> {
    if (this.saving) {
      return null;
    }
    this.saving = true;
    this.fieldErrors = {};
    this.message = null;
    this.created = null;
    try {
      const challenge = await challengeApi.create(this.#body(), this.today);
      this.created = challenge.name;
      this.#clear();
      return challenge;
    } catch (error) {
      if (hasStatus(error, HTTP_STATUS.badRequest)) {
        const { today: todayErrors, ...rest } = error.fieldErrors;
        this.fieldErrors = rest;
        this.message = todayErrors?.[0] ?? null;
      } else {
        this.message = toMessage(error);
      }
      return null;
    } finally {
      this.saving = false;
    }
  }

  /** The request body; an empty description is null. */
  #body(): Parameters<typeof challengeApi.create>[0] {
    return {
      name: this.name,
      description: this.description.trim() === '' ? null : this.description,
      activityType: this.activityType as ActivityType,
      startDate: this.startDate,
      endDate: this.endDate,
      target: this.target as number,
    };
  }

  /** Empties the form after a create, keeping the start date. */
  #clear(): void {
    this.name = '';
    this.description = '';
    this.activityType = '';
    this.endDate = '';
    this.target = null;
  }
}
