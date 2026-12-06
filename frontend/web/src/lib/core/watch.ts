// Re-reading a value that events update a few seconds after an action, such as a streak after a
// log or challenge progress after a join (specs/004 clarification Q4, specs/005 research R15).
import { WATCH_INTERVAL_MS, WATCH_TIMEOUT_MS } from './constants.ts';
import type { WatchPlan } from './types.ts';

/**
 * Reads every `intervalMs` until `changed(reading, previous)`, and resolves with that reading.
 * After `timeoutMs` it resolves with the last successful reading (or `previous` if none
 * succeeded). A failed reading is skipped. When `signal` aborts it stops at once and resolves with
 * `previous`. It never rejects. With `follow`, it passes every reading on and reads until the
 * timeout instead.
 */
export function watchUntilChanged<T>(previous: T, plan: WatchPlan<T>): Promise<T> {
  const { read, changed, follow, signal, intervalMs = WATCH_INTERVAL_MS, timeoutMs = WATCH_TIMEOUT_MS } = plan;
  return new Promise<T>((resolve) => {
    if (signal?.aborted) {
      resolve(previous);
      return;
    }
    let last = previous;
    let finished = false;
    let next: ReturnType<typeof setTimeout> | undefined;

    const finish = (value: T): void => {
      if (finished) {
        return;
      }
      finished = true;
      clearTimeout(next);
      clearTimeout(deadline);
      signal?.removeEventListener('abort', onAbort);
      resolve(value);
    };
    const onAbort = (): void => finish(previous);

    const attempt = async (): Promise<void> => {
      try {
        const reading = await read();
        if (finished) {
          return;
        }
        if (changed(reading, previous) && !follow) {
          finish(reading);
          return;
        }
        last = reading;
        follow?.(reading);
      } catch {
        // Skipped: the shown value stays, and the next reading may succeed.
      }
      if (!finished) {
        next = setTimeout(() => void attempt(), intervalMs);
      }
    };

    const deadline = setTimeout(() => finish(last), timeoutMs);
    signal?.addEventListener('abort', onAbort, { once: true });
    next = setTimeout(() => void attempt(), intervalMs);
  });
}
