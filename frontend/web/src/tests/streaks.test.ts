// loadStreaks and watchStreak (specs/004-event-pipeline-streaks contracts/web-routes.md, data-model.md
// section 11). Fake timers drive the watch's interval and timeout.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import { ApiProblem } from '#lib/api/client.ts';
import { session } from '#lib/session.svelte.ts';
import { loadStreaks, watchStreak } from '#lib/streaks.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';

const TODAY = '2026-11-30';

const streak = (habitId: string, currentStreak: number, longestStreak: number) => ({ habitId, currentStreak, longestStreak });
const streakPage = (items: unknown[], total: number, page = 1) => json({ items, page, pageSize: 100, total });

/** Tracks a promise's value, so a test can check whether it has settled yet. */
function settle<T>(promise: Promise<T>) {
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
    const fetch = stubFetch(
      streakPage([streak('a', 2, 5), streak('b', 0, 3)], 3),
      streakPage([streak('c', 1, 1)], 3, 2),
    );

    const streaks = await loadStreaks(TODAY);

    expect([...streaks.keys()]).toEqual(['a', 'b', 'c']);
    expect(streaks.get('b')).toEqual(streak('b', 0, 3));
    expect(call(fetch, 0).url).toBe(`/api/tracking/streaks?today=${TODAY}&page=1&pageSize=100`);
    expect(call(fetch, 1).url).toBe(`/api/tracking/streaks?today=${TODAY}&page=2&pageSize=100`);
    expect(fetch).toHaveBeenCalledTimes(2);
  });

  it('returns an empty map when the caller has no streaks', async () => {
    const fetch = stubFetch(streakPage([], 0));

    expect((await loadStreaks(TODAY)).size).toBe(0);
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('rejects with an unavailable problem on a 503', async () => {
    stubFetch(problem(503));

    const error = await loadStreaks(TODAY).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiProblem);
    expect((error as ApiProblem).isUnavailable).toBe(true);
  });
});

describe('watchStreak', () => {
  const previous = streak('habit-1', 2, 4);

  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    vi.useFakeTimers();
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('re-reads every interval and resolves with the first changed reading', async () => {
    const fetch = stubFetch(json(previous), json(previous), json(streak('habit-1', 3, 4)));

    const result = settle(watchStreak('habit-1', previous, TODAY));

    await vi.advanceTimersByTimeAsync(999);
    expect(fetch).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);
    expect(fetch).toHaveBeenCalledTimes(1);
    expect(call(fetch, 0).url).toBe(`/api/tracking/habits/habit-1/streak?today=${TODAY}`);
    await vi.advanceTimersByTimeAsync(1000);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(1000);
    expect(result.done).toBe(true);
    expect(result.value).toEqual(streak('habit-1', 3, 4));

    await vi.advanceTimersByTimeAsync(5000);
    expect(fetch).toHaveBeenCalledTimes(3);
  });

  it('counts a change in the longest streak alone', async () => {
    stubFetch(json(streak('habit-1', 2, 5)));

    const result = settle(watchStreak('habit-1', previous, TODAY));
    await vi.advanceTimersByTimeAsync(1000);

    expect(result.value).toEqual(streak('habit-1', 2, 5));
  });

  it('resolves with the last reading after the timeout and stops reading', async () => {
    const fetch = vi.fn(async () => json({ ...previous }));
    vi.stubGlobal('fetch', fetch);

    const result = settle(watchStreak('habit-1', previous, TODAY, { intervalMs: 1000, timeoutMs: 10_000 }));

    await vi.advanceTimersByTimeAsync(9_999);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(1);
    expect(result.done).toBe(true);
    expect(result.value).toEqual(previous);
    const reads = fetch.mock.calls.length;
    expect(reads).toBeGreaterThanOrEqual(9);

    await vi.advanceTimersByTimeAsync(5000);
    expect(fetch.mock.calls.length).toBe(reads);
  });

  it('skips failed readings and keeps watching', async () => {
    let reads = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        reads++;
        if (reads === 1) {
          return problem(503);
        }
        if (reads === 2) {
          throw new TypeError('network down');
        }
        return json(streak('habit-1', 3, 4));
      }),
    );

    const result = settle(watchStreak('habit-1', previous, TODAY));

    await vi.advanceTimersByTimeAsync(2000);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(1000);
    expect(result.value).toEqual(streak('habit-1', 3, 4));
  });

  it('resolves with previous after the timeout when every reading fails', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => problem(503)));

    const result = settle(watchStreak('habit-1', previous, TODAY, { timeoutMs: 3000 }));
    await vi.advanceTimersByTimeAsync(3000);

    expect(result.value).toBe(previous);
  });

  it('resolves with previous at once when the signal aborts', async () => {
    const fetch = vi.fn(async () => json(previous));
    vi.stubGlobal('fetch', fetch);
    const controller = new AbortController();

    const result = settle(watchStreak('habit-1', previous, TODAY, { signal: controller.signal }));
    await vi.advanceTimersByTimeAsync(1000);
    expect(fetch).toHaveBeenCalledTimes(1);

    controller.abort();
    await vi.advanceTimersByTimeAsync(0);
    expect(result.value).toBe(previous);

    await vi.advanceTimersByTimeAsync(10_000);
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('in follow mode, reports every reading past the first change and resolves with the last at the timeout', async () => {
    const intermediate = streak('habit-1', 3, 4);
    const final = streak('habit-1', 0, 4);
    const fetch = stubFetch(json(previous), json(intermediate), json(final));
    const seen: unknown[] = [];

    const result = settle(watchStreak('habit-1', previous, TODAY, { timeoutMs: 4000, follow: (s) => seen.push(s) }));

    await vi.advanceTimersByTimeAsync(2000);
    expect(result.done).toBe(false);
    expect(seen).toEqual([previous, intermediate]);
    await vi.advanceTimersByTimeAsync(2000);
    expect(result.done).toBe(true);
    expect(result.value).toEqual(final);
    expect(seen).toEqual([previous, intermediate, final]);

    await vi.advanceTimersByTimeAsync(5000);
    expect(fetch).toHaveBeenCalledTimes(3);
  });

  it('reads nothing when the signal has already aborted', async () => {
    const fetch = vi.fn(async () => json(previous));
    vi.stubGlobal('fetch', fetch);
    const controller = new AbortController();
    controller.abort();

    expect(await watchStreak('habit-1', previous, TODAY, { signal: controller.signal })).toBe(previous);
    await vi.advanceTimersByTimeAsync(10_000);
    expect(fetch).not.toHaveBeenCalled();
  });
});
