// Every page of the caller's own habits, for the dashboard's active list and the history's name join
// (specs/003-habits-activity-logging research R13). Reads GET /api/habits 100 at a time.
import { habitApi, type Habit, type HabitStatus } from './api/client.ts';

const PAGE_SIZE = 100;

/** Every habit of the caller in one of `statuses`, newest first. */
export async function allOwnHabits(statuses: readonly HabitStatus[]): Promise<Habit[]> {
  const habits: Habit[] = [];
  for (let page = 1; ; page++) {
    const result = await habitApi.listOwnHabits({ status: statuses, page, pageSize: PAGE_SIZE });
    habits.push(...result.items);
    if (result.items.length === 0 || habits.length >= result.total) {
      return habits;
    }
  }
}
