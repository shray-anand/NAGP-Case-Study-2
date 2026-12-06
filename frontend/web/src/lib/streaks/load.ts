// The caller's streaks for the dashboard, the habit list and the habit page (specs/004
// contracts/web-routes.md, data-model.md section 11), read a page at a time.
import { MAX_PAGE_SIZE } from '#lib/api/constants.ts';
import { trackingApi } from '#lib/api/tracking.ts';
import type { Streak } from '#lib/api/types.ts';

/** A habit with no streak data: "No streak yet". */
export function noStreak(habitId: string): Streak {
  return { habitId, currentStreak: 0, longestStreak: 0 };
}

/** Every streak of the caller, keyed by habit ID. A habit not in the map has none yet. */
export async function loadStreaks(today: string): Promise<Map<string, Streak>> {
  const streaks = new Map<string, Streak>();
  let read = 0;
  for (let page = 1; ; page++) {
    const result = await trackingApi.listStreaks({ today, page, pageSize: MAX_PAGE_SIZE });
    for (const item of result.items) {
      streaks.set(item.habitId, item);
    }
    read += result.items.length;
    if (result.items.length === 0 || read >= result.total) {
      return streaks;
    }
  }
}
