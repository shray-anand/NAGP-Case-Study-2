// One habit's week for tp-week-ribbon (data-model.md section 1): today and the 6 days before, each
// with its stored status, whether today's rules let it be logged, and its place in a run of done
// days. Pure, so the pages and the tests share one rule.
import type { ActivityEntry, Habit } from '#lib/api/types.ts';
import { addDays, loggableDays } from '#lib/core/dates.ts';
import { RIBBON_DAYS } from './constants.ts';
import type { RibbonBand, RibbonDay, RibbonStatus } from './types.ts';

/** The ribbon's dates, oldest first, ending today. */
export function ribbonDates(today: string): string[] {
  return Array.from({ length: RIBBON_DAYS }, (_, index) => addDays(today, index - (RIBBON_DAYS - 1)));
}

/** A day's place in a run of 2 or more done days; days before the window aren't read. */
function bandOf(statuses: readonly RibbonStatus[], index: number): RibbonBand {
  if (statuses[index] !== 'done') {
    return 'none';
  }
  const before = statuses[index - 1] === 'done';
  const after = statuses[index + 1] === 'done';
  if (before && after) {
    return 'middle';
  }
  if (after) {
    return 'start';
  }
  return before ? 'end' : 'none';
}

/**
 * The week of `habit` ending `today`, from its `entries` (any habit's: others are ignored). A day
 * is selectable exactly when the app offers Done and Missed for it: the habit is active and the
 * day is in its logging window, never before the local date it was created (FR-011).
 */
export function buildRibbon(habit: Habit, entries: readonly ActivityEntry[], today: string): RibbonDay[] {
  const dates = ribbonDates(today);
  const stored = new Map(
    entries.filter((entry) => entry.habitId === habit.id).map((entry) => [entry.activityDate, entry]),
  );
  const statuses: RibbonStatus[] = dates.map((date) => stored.get(date)?.status ?? 'unlogged');
  const loggable = habit.status === 'active' ? new Set(loggableDays(habit.createdAt, today)) : new Set<string>();
  return dates.map((date, index) => ({
    date,
    status: statuses[index]!,
    selectable: loggable.has(date),
    band: bandOf(statuses, index),
    isToday: date === today,
  }));
}
