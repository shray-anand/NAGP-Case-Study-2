// The habit pages' fixed values: the ribbon's length (specs/009 R3) and the list filters' statuses
// and defaults (specs/003 data-model.md section 9).
import type { ActivityType, EntryStatus, HabitStatus } from '#lib/api/types.ts';

/** Every activity type, in the canonical order (specs/003 data-model.md section 4); each colours its charts. */
export const ACTIVITY_TYPES: readonly ActivityType[] = ['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition'];

/** The ribbon's days: today and the 6 before it (FR-009). */
export const RIBBON_DAYS = 7;

/** The habit statuses, in filter order, and the list's default: active and completed. */
export const HABIT_STATUSES: readonly HabitStatus[] = ['active', 'completed', 'archived'];
export const DEFAULT_HABIT_STATUSES: readonly HabitStatus[] = ['active', 'completed'];

/** The statuses an entry can have. */
export const ENTRY_STATUSES: readonly EntryStatus[] = ['done', 'missed'];

/** How many days the history shows by default, today included. */
export const DEFAULT_HISTORY_DAYS = 30;

/** The habit lists' page size. */
export const HABIT_PAGE_SIZE = 20;
