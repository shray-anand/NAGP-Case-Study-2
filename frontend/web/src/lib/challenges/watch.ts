// The caller's challenge progress after a join or a log (specs/005 research R15): progress is
// computed from events, so it can trail them by a few seconds, and the watch re-reads until it
// changes.
import { challengeApi } from '#lib/api/challenge.ts';
import type { Progress } from '#lib/api/types.ts';
import { watchUntilChanged } from '#lib/core/watch.ts';
import type { WatchProgressOptions } from './types.ts';

/** The progress of a challenge the caller hasn't joined, or whose join isn't processed yet. */
export function noProgress(challengeId: string): Progress {
  return { challengeId, countedDays: 0, percentComplete: 0 };
}

/**
 * Re-reads the caller's progress in one challenge until `countedDays` or `percentComplete`
 * differs from `previous` (see watchUntilChanged for the timing and aborting). It never rejects.
 */
export function watchProgress(
  challengeId: string,
  previous: Progress,
  options: WatchProgressOptions = {},
): Promise<Progress> {
  return watchUntilChanged(previous, {
    ...options,
    read: () => challengeApi.getProgress(challengeId),
    changed: (reading, before) =>
      reading.countedDays !== before.countedDays || reading.percentComplete !== before.percentComplete,
  });
}
