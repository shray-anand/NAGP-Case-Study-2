// Reading every page of the caller's habits and entries (specs/003 research R13): the lists are
// read 100 at a time until the total is reached.
import { MAX_PAGE_SIZE } from '#lib/api/constants.ts';
import { habitApi } from '#lib/api/habit.ts';
import { trackingApi } from '#lib/api/tracking.ts';
import type { ActivityEntry, EntryListQuery, Habit, HabitStatus } from '#lib/api/types.ts';

/** Every habit of the caller in one of `statuses`, newest first. */
export async function allOwnHabits(statuses: readonly HabitStatus[]): Promise<Habit[]> {
  const habits: Habit[] = [];
  for (let page = 1; ; page++) {
    const result = await habitApi.listOwnHabits({ status: statuses, page, pageSize: MAX_PAGE_SIZE });
    habits.push(...result.items);
    if (result.items.length === 0 || habits.length >= result.total) {
      return habits;
    }
  }
}

/** Every entry of the caller that matches `query`, for example one week of every habit. */
export async function allEntries(query: Omit<EntryListQuery, 'page' | 'pageSize'>): Promise<ActivityEntry[]> {
  const entries: ActivityEntry[] = [];
  for (let page = 1; ; page++) {
    const result = await trackingApi.listEntries({ ...query, page, pageSize: MAX_PAGE_SIZE });
    entries.push(...result.items);
    if (result.items.length === 0 || entries.length >= result.total) {
      return entries;
    }
  }
}
