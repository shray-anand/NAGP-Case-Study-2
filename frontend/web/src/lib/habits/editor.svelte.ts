// The habit page's edit form and status changes (specs/003 contracts/web-routes.md, FR-036): the
// fields, a 400's field errors, the form message and the notice after a save or a status change.
import { habitApi } from '#lib/api/habit.ts';
import type { Habit, Visibility } from '#lib/api/types.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { formErrors } from '#lib/core/forms.ts';
import type { FormError } from '#lib/core/types.ts';
import { habitMessages as m } from '#lib/messages/habits.ts';
import type { ClosingStatus } from './types.ts';

/** One habit's editable fields and the outcome of the last change. */
export class HabitEditor {
  name = $state('');
  description = $state('');
  visibility = $state<Visibility>('private');
  fieldErrors = $state<Record<string, string[]>>({});
  message = $state<string | null>(null);
  notice = $state<string | null>(null);
  saving = $state(false);

  /** The summary's field errors, in form order. */
  get errors(): FormError[] {
    return formErrors(this.fieldErrors, { name: m.name, description: m.description, visibility: m.visibility });
  }

  /** Fills the fields from the stored habit. */
  reset(habit: Habit): void {
    this.name = habit.name;
    this.description = habit.description ?? '';
    this.visibility = habit.visibility;
  }

  /** Saves the fields; returns the stored habit, or null when the save failed. */
  async save(habit: Habit): Promise<Habit | null> {
    return this.#change(async () => {
      const description = this.description.trim() === '' ? null : this.description;
      const body = { name: this.name, description, visibility: this.visibility, activityType: habit.activityType };
      const saved = await habitApi.updateHabit(habit.id, body);
      this.notice = m.saved;
      return saved;
    });
  }

  /** Completes or archives the habit, after the page has asked; returns the stored habit or null. */
  async close(habit: Habit, status: ClosingStatus): Promise<Habit | null> {
    return this.#change(async () => {
      const saved = await habitApi.setHabitStatus(habit.id, { status });
      this.notice = status === 'completed' ? m.markedCompleted : m.archived;
      return saved;
    });
  }

  /** Runs one change at a time, clearing the last outcome and recording this one's. */
  async #change(run: () => Promise<Habit>): Promise<Habit | null> {
    if (this.saving) {
      return null;
    }
    this.saving = true;
    this.fieldErrors = {};
    this.message = null;
    this.notice = null;
    try {
      const saved = await run();
      this.reset(saved);
      return saved;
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
