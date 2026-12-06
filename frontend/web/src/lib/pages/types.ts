// The page state classes' types (specs/009-ui-makeover-standards contracts/app-structure.md).
import type { ActivityEntry, Habit } from '#lib/api/types.ts';

/** The member's active habits and their entries for the ribbon's week. */
export interface HabitWeek {
  habits: Habit[];
  entries: ActivityEntry[];
}
