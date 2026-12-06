// The streak reads' types (specs/004-event-pipeline-streaks data-model.md section 11).
import type { Streak } from '#lib/api/types.ts';
import type { WatchOptions } from '#lib/core/types.ts';

/** Options for watchStreak. */
export interface WatchStreakOptions extends WatchOptions {
  /**
   * Follow mode: the watch doesn't stop at the first change. It passes every successful reading to
   * `follow` and resolves with the last one at the timeout. For a log whose baseline may be out of
   * date (an earlier watch of the same habit hadn't finished, or the streaks were still loading):
   * the first change may then be the earlier log's, not this one's.
   */
  follow?: (reading: Streak) => void;
}
