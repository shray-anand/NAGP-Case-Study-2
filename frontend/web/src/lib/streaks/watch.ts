// A habit's streak after a log (specs/004 clarification Q4): streaks are computed from events, so
// one can trail a just-logged day by a few seconds, and the watch re-reads until it changes.
import { trackingApi } from '#lib/api/tracking.ts';
import type { Streak } from '#lib/api/types.ts';
import { watchUntilChanged } from '#lib/core/watch.ts';
import type { WatchStreakOptions } from './types.ts';

/**
 * Re-reads one habit's streak until `currentStreak` or `longestStreak` differs from `previous`
 * (see watchUntilChanged for the timing, aborting and follow mode). It never rejects.
 */
export function watchStreak(
  habitId: string,
  previous: Streak,
  today: string,
  options: WatchStreakOptions = {},
): Promise<Streak> {
  return watchUntilChanged(previous, {
    ...options,
    read: () => trackingApi.getStreak(habitId, today),
    changed: (reading, before) =>
      reading.currentStreak !== before.currentStreak || reading.longestStreak !== before.longestStreak,
  });
}
