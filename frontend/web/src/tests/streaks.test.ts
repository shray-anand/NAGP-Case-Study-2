// loadStreaks and watchStreak (specs/004-event-pipeline-streaks contracts/web-routes.md, data-model.md
// section 11). Fake timers drive the watch's interval and timeout.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import { ApiProblem } from '#lib/core/errors.ts';
import { session } from '#lib/session/session.svelte.ts';
import { loadStreaks } from '#lib/streaks/load.ts';
import { watchStreak } from '#lib/streaks/watch.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';
import type { Streak } from '#lib/api/types.ts';
import { HTTP_STATUS, WATCH_INTERVAL_MS, WATCH_TIMEOUT_MS } from '#lib/core/constants.ts';
import { FULL_PAGE_SIZE, LONG_AFTER_MS } from './constants.ts';

const today = '2026-11-30';

const streak = (habitId: string, figures: { currentStreak: number; longestStreak: number }): Streak => ({
  habitId,
  ...figures,
});
const streakPage = (items: unknown[], total: number, page = 1): Response =>
  json({ items, page, pageSize: FULL_PAGE_SIZE, total });

/** Tracks a promise's value, so a test can check whether it has settled yet. */
function settle<T>(promise: Promise<T>): { done: boolean; value?: T } {
  const state: { done: boolean; value?: T } = { done: false };
  void promise.then((value) => {
    state.done = true;
    state.value = value;
  });
  return state;
}

describe('loadStreaks', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
  });

  afterEach(() => vi.unstubAllGlobals());

  it('reads every page into a map keyed by habit', async () => {
    const total = 3;
    const fetch = stubFetch(
      streakPage(
        [streak('a', { currentStreak: 2, longestStreak: 5 }), streak('b', { currentStreak: 0, longestStreak: 3 })],
        total,
      ),
      streakPage([streak('c', { currentStreak: 1, longestStreak: 1 })], total, 2),
    );

    const streaks = await loadStreaks(today);

    expect([...streaks.keys()]).toEqual(['a', 'b', 'c']);
    expect(streaks.get('b')).toEqual(streak('b', { currentStreak: 0, longestStreak: 3 }));
    expect(call(fetch, 0).url).toBe(`/api/tracking/streaks?today=${today}&page=1&pageSize=100`);
    expect(call(fetch, 1).url).toBe(`/api/tracking/streaks?today=${today}&page=2&pageSize=100`);
    expect(fetch).toHaveBeenCalledTimes(2);
  });

  it('returns an empty map when the caller has no streaks', async () => {
    const fetch = stubFetch(streakPage([], 0));

    expect((await loadStreaks(today)).size).toBe(0);
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('rejects with an unavailable problem on a 503', async () => {
    stubFetch(problem(HTTP_STATUS.unavailable));

    const error = await loadStreaks(today).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiProblem);
    expect((error as ApiProblem).isUnavailable).toBe(true);
  });
});

describe('watchStreak', () => {
  const previous = streak('habit-1', { currentStreak: 2, longestStreak: 4 });

  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('re-reads every interval and resolves with the first changed reading', async () => {
    const fetch = stubFetch(
      json(previous),
      json(previous),
      json(streak('habit-1', { currentStreak: 3, longestStreak: 4 })),
    );
    const readings = 3;

    const result = settle(watchStreak('habit-1', previous, today));

    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS - 1);
    expect(fetch).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);
    expect(fetch).toHaveBeenCalledTimes(1);
    expect(call(fetch, 0).url).toBe(`/api/tracking/habits/habit-1/streak?today=${today}`);
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(result.done).toBe(true);
    expect(result.value).toEqual(streak('habit-1', { currentStreak: 3, longestStreak: 4 }));

    await vi.advanceTimersByTimeAsync(LONG_AFTER_MS);
    expect(fetch).toHaveBeenCalledTimes(readings);
  });

  it('counts a change in the longest streak alone', async () => {
    stubFetch(json(streak('habit-1', { currentStreak: 2, longestStreak: 5 })));

    const result = settle(watchStreak('habit-1', previous, today));
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);

    expect(result.value).toEqual(streak('habit-1', { currentStreak: 2, longestStreak: 5 }));
  });

  it('resolves with the last reading after the timeout and stops reading', async () => {
    const fetch = vi.fn(async () => json({ ...previous }));
    vi.stubGlobal('fetch', fetch);

    const result = settle(watchStreak('habit-1', previous, today, { intervalMs: 1000, timeoutMs: 10_000 }));

    await vi.advanceTimersByTimeAsync(WATCH_TIMEOUT_MS - 1);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(1);
    expect(result.done).toBe(true);
    expect(result.value).toEqual(previous);
    const reads = fetch.mock.calls.length;
    expect(reads).toBeGreaterThanOrEqual(WATCH_TIMEOUT_MS / WATCH_INTERVAL_MS - 1);

    await vi.advanceTimersByTimeAsync(LONG_AFTER_MS);
    expect(fetch.mock.calls.length).toBe(reads);
  });

  it('skips failed readings and keeps watching', async () => {
    let reads = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        reads++;
        if (reads === 1) {
          return problem(HTTP_STATUS.unavailable);
        }
        if (reads === 2) {
          throw new TypeError('network down');
        }
        return json(streak('habit-1', { currentStreak: 3, longestStreak: 4 }));
      }),
    );

    const result = settle(watchStreak('habit-1', previous, today));

    await vi.advanceTimersByTimeAsync(2 * WATCH_INTERVAL_MS);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(result.value).toEqual(streak('habit-1', { currentStreak: 3, longestStreak: 4 }));
  });

  it('resolves with previous after the timeout when every reading fails', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => problem(HTTP_STATUS.unavailable)),
    );

    const timeoutMs = 3000;
    const result = settle(watchStreak('habit-1', previous, today, { timeoutMs }));
    await vi.advanceTimersByTimeAsync(timeoutMs);

    expect(result.value).toBe(previous);
  });

  it('resolves with previous at once when the signal aborts', async () => {
    const fetch = vi.fn(async () => json(previous));
    vi.stubGlobal('fetch', fetch);
    const controller = new AbortController();

    const result = settle(watchStreak('habit-1', previous, today, { signal: controller.signal }));
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(fetch).toHaveBeenCalledTimes(1);

    controller.abort();
    await vi.advanceTimersByTimeAsync(0);
    expect(result.value).toBe(previous);

    await vi.advanceTimersByTimeAsync(WATCH_TIMEOUT_MS);
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('in follow mode, reports every reading past the first change and resolves with the last at the timeout', async () => {
    const intermediate = streak('habit-1', { currentStreak: 3, longestStreak: 4 });
    const final = streak('habit-1', { currentStreak: 0, longestStreak: 4 });
    const fetch = stubFetch(json(previous), json(intermediate), json(final));
    const readings = 3;
    const seen: unknown[] = [];

    const timeoutMs = 4000;
    const result = settle(watchStreak('habit-1', previous, today, { timeoutMs, follow: (s) => seen.push(s) }));

    await vi.advanceTimersByTimeAsync(2 * WATCH_INTERVAL_MS);
    expect(result.done).toBe(false);
    expect(seen).toEqual([previous, intermediate]);
    await vi.advanceTimersByTimeAsync(2 * WATCH_INTERVAL_MS);
    expect(result.done).toBe(true);
    expect(result.value).toEqual(final);
    expect(seen).toEqual([previous, intermediate, final]);

    await vi.advanceTimersByTimeAsync(LONG_AFTER_MS);
    expect(fetch).toHaveBeenCalledTimes(readings);
  });

  it('reads nothing when the signal has already aborted', async () => {
    const fetch = vi.fn(async () => json(previous));
    vi.stubGlobal('fetch', fetch);
    const controller = new AbortController();
    controller.abort();

    expect(await watchStreak('habit-1', previous, today, { signal: controller.signal })).toBe(previous);
    await vi.advanceTimersByTimeAsync(WATCH_TIMEOUT_MS);
    expect(fetch).not.toHaveBeenCalled();
  });
});
