// The activity types (specs/003-habits-activity-logging data-model.md section 4): checking a value
// from a URL or a form, and a type's label. The labels live in messages/habits.ts and are typed
// against contracts/openapi/habit.yaml, so a type added there and missing here fails to compile.
import type { ActivityType } from '#lib/api/types.ts';
import { habitMessages } from '#lib/messages/habits.ts';

/** Whether `value` is one of the activity types. */
export function isActivityType(value: unknown): value is ActivityType {
  return typeof value === 'string' && Object.hasOwn(habitMessages.activityTypes, value);
}

/** The label for `type`, or the raw value for a type this build doesn't know. */
export function activityTypeLabel(type: string): string {
  return isActivityType(type) ? habitMessages.activityTypes[type] : type;
}
