// Streak reads for the dashboard, the habit list and the habit page (specs/004-event-pipeline-streaks
// contracts/web-routes.md, data-model.md section 11). Streaks are computed asynchronously from the
// logged days, so a streak can trail a just-logged day by a few seconds: watchStreak re-reads until
// it changes, for a bounded time.
import { trackingApi, type Streak } from './api/client.ts';

/** The largest page the streak list allows. */
const PAGE_SIZE = 100;

/** How often a watch re-reads, and how long it keeps trying (clarification Q4). */
export const WATCH_INTERVAL_MS = 1000;
export const WATCH_TIMEOUT_MS = 10_000;

/** Options for watchStreak. */
export interface WatchStreakOptions {
  /** Time between readings. Default 1000 ms. */
  intervalMs?: number;
  /** When to give up and resolve with the last reading. Default 10 000 ms. */
  timeoutMs?: number;
  /** Stops the watch at once; it then resolves with `previous`. */
  signal?: AbortSignal;
  /**
   * Follow mode: the watch doesn't stop at the first change. It passes every successful reading to
   * `follow` and resolves with the last one at the timeout. For a log whose baseline may be out of
   * date (an earlier watch of the same habit hadn't finished, or the streaks were still loading):
   * the first change may then be the earlier log's, not this one's.
   */
  follow?: (reading: Streak) => void;
}

/** A habit with no streak data: "No streak yet". */
export function noStreak(habitId: string): Streak {
  return { habitId, currentStreak: 0, longestStreak: 0 };
}

/** Every streak of the caller, keyed by habit ID, read 100 at a time. A habit not in the map has none yet. */
export async function loadStreaks(today: string): Promise<Map<string, Streak>> {
  const streaks = new Map<string, Streak>();
  let read = 0;
  for (let page = 1; ; page++) {
    const result = await trackingApi.listStreaks({ today, page, pageSize: PAGE_SIZE });
    for (const item of result.items) {
      streaks.set(item.habitId, item);
    }
    read += result.items.length;
    if (result.items.length === 0 || read >= result.total) {
      return streaks;
    }
  }
}

/**
 * Re-reads one habit's streak every `intervalMs` until `currentStreak` or `longestStreak` differs
 * from `previous`, and resolves with that reading. After `timeoutMs` it resolves with the last
 * successful reading (or `previous` if none succeeded). A failed reading is skipped. When `signal`
 * aborts, it stops at once and resolves with `previous`. It never rejects. With `follow`, it reads
 * until the timeout instead (see WatchStreakOptions.follow).
 */
export function watchStreak(habitId: string, previous: Streak, today: string, options: WatchStreakOptions = {}): Promise<Streak> {
  const { intervalMs = WATCH_INTERVAL_MS, timeoutMs = WATCH_TIMEOUT_MS, signal, follow } = options;

  return new Promise<Streak>((resolve) => {
    if (signal?.aborted) {
      resolve(previous);
      return;
    }

    let last = previous;
    let finished = false;
    let next: ReturnType<typeof setTimeout> | undefined;

    const finish = (value: Streak) => {
      if (finished) {
        return;
      }
      finished = true;
      clearTimeout(next);
      clearTimeout(deadline);
      signal?.removeEventListener('abort', onAbort);
      resolve(value);
    };
    const onAbort = () => finish(previous);

    const read = async () => {
      try {
        const reading = await trackingApi.getStreak(habitId, today);
        if (finished) {
          return;
        }
        const changed = reading.currentStreak !== previous.currentStreak || reading.longestStreak !== previous.longestStreak;
        if (changed && !follow) {
          finish(reading);
          return;
        }
        last = reading;
        follow?.(reading);
      } catch {
        // Skipped: the shown value stays, and the next reading may succeed.
      }
      if (!finished) {
        next = setTimeout(() => void read(), intervalMs);
      }
    };

    const deadline = setTimeout(() => finish(last), timeoutMs);
    signal?.addEventListener('abort', onAbort, { once: true });
    next = setTimeout(() => void read(), intervalMs);
  });
}
