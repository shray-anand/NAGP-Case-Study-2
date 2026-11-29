// Display labels for the activity types (specs/003-habits-activity-logging data-model.md section 4).
// The type comes from contracts/openapi/habit.yaml, the canonical list, so a type added there and
// missing here fails to compile.
import type { ActivityType } from './api/client.ts';

export const ACTIVITY_TYPE_LABELS: Record<ActivityType, string> = {
  exercise: 'Exercise',
  hydration: 'Hydration',
  sleep: 'Sleep',
  mindfulness: 'Mindfulness',
  nutrition: 'Nutrition',
};

/** Every activity type, in the canonical order. */
export const ACTIVITY_TYPES = Object.keys(ACTIVITY_TYPE_LABELS) as ActivityType[];

/** Whether `value` is one of the activity types. */
export function isActivityType(value: unknown): value is ActivityType {
  return typeof value === 'string' && Object.hasOwn(ACTIVITY_TYPE_LABELS, value);
}

/** The label for `type`, or the raw value for a type this build doesn't know. */
export function activityTypeLabel(type: string): string {
  return isActivityType(type) ? ACTIVITY_TYPE_LABELS[type] : type;
}
