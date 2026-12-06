// The new-habit form's state (contracts/app-structure.md, specs/003 FR-036): the fields, with the
// activity type a challenge page may preselect (specs/005 FR-005), a 400's field errors and the
// form message. The page goes to the new habit once it is created.
import { isActivityType } from '#lib/habits/activity-types.ts';
import { habitApi } from '#lib/api/habit.ts';
import type { ActivityType, Habit, Visibility } from '#lib/api/types.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { formErrors } from '#lib/core/forms.ts';
import type { FormError } from '#lib/core/types.ts';
import { habitMessages as m } from '#lib/messages/habits.ts';

/** A habit being created. */
export class NewHabitForm {
  name = $state('');
  description = $state('');
  activityType = $state<ActivityType | ''>('');
  visibility = $state<Visibility>('private');
  fieldErrors = $state<Record<string, string[]>>({});
  message = $state<string | null>(null);
  saving = $state(false);

  constructor(preselected: string | null) {
    this.activityType = isActivityType(preselected) ? preselected : '';
  }

  /** The summary's field errors, in form order. */
  get errors(): FormError[] {
    return formErrors(this.fieldErrors, {
      name: m.name,
      description: m.description,
      activityType: m.activityType,
      visibility: m.visibility,
    });
  }

  /** Creates the habit; returns it, or null when the service refused it. */
  async submit(): Promise<Habit | null> {
    if (this.saving) {
      return null;
    }
    this.saving = true;
    this.fieldErrors = {};
    this.message = null;
    try {
      return await habitApi.createHabit({
        name: this.name,
        description: this.description.trim() === '' ? null : this.description,
        // An unchosen type is sent as-is, so the service answers with the field's message.
        activityType: this.activityType as ActivityType,
        visibility: this.visibility,
      });
    } catch (error) {
      if (hasStatus(error, HTTP_STATUS.badRequest)) {
        this.fieldErrors = error.fieldErrors;
      } else {
        this.message = toMessage(error);
      }
      return null;
    } finally {
      this.saving = false;
    }
  }
}
