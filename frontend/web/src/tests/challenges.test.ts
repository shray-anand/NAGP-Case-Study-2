// watchProgress, leaderboardRows and the card lines (specs/005-challenges-leaderboards-badges
// contracts/web-routes.md "Helpers", data-model.md section 18). Fake timers drive the watch.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import type { Leaderboard, Progress } from '#lib/api/types.ts';
import { leaderboardRows } from '#lib/challenges/leaderboard.ts';
import { ownTeamLine, progressText } from '#lib/messages/challenges.ts';
import { watchProgress } from '#lib/challenges/watch.ts';
import { session } from '#lib/session/session.svelte.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';
import { HTTP_STATUS, WATCH_INTERVAL_MS, WATCH_TIMEOUT_MS } from '#lib/core/constants.ts';
import { LONG_AFTER_MS } from './constants.ts';

const challengeId = 'challenge-1';
const progress = (figures: Pick<Progress, 'countedDays' | 'percentComplete'>): Progress => ({
  challengeId,
  ...figures,
});

/** Tracks a promise's value, so a test can check whether it has settled yet. */
function settle<T>(promise: Promise<T>): { done: boolean; value?: T } {
  const state: { done: boolean; value?: T } = { done: false };
  void promise.then((value) => {
    state.done = true;
    state.value = value;
  });
  return state;
}

describe('watchProgress', () => {
  const previous = progress({ countedDays: 0, percentComplete: 0 });

  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.unstubAllGlobals();
  });

  it('re-reads every second and resolves on the first changed reading', async () => {
    const fetch = stubFetch(json(previous), json(previous), json(progress({ countedDays: 1, percentComplete: 50 })));
    const readings = 3;

    const result = settle(watchProgress(challengeId, previous));

    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS - 1);
    expect(fetch).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);
    expect(call(fetch, 0).url).toBe(`/api/challenges/${challengeId}/progress`);
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(result.value).toEqual(progress({ countedDays: 1, percentComplete: 50 }));

    await vi.advanceTimersByTimeAsync(LONG_AFTER_MS);
    expect(fetch).toHaveBeenCalledTimes(readings);
  });

  it('resolves with the last reading after the timeout and stops reading', async () => {
    const fetch = vi.fn(async () => json({ ...previous }));
    vi.stubGlobal('fetch', fetch);

    const result = settle(watchProgress(challengeId, previous, { intervalMs: 1000, timeoutMs: 10_000 }));

    await vi.advanceTimersByTimeAsync(WATCH_TIMEOUT_MS - 1);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(1);
    expect(result.value).toEqual(previous);
    const reads = fetch.mock.calls.length;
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
        return json(progress({ countedDays: 1, percentComplete: 100 }));
      }),
    );

    const result = settle(watchProgress(challengeId, previous));

    await vi.advanceTimersByTimeAsync(2 * WATCH_INTERVAL_MS);
    expect(result.done).toBe(false);
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    expect(result.value).toEqual(progress({ countedDays: 1, percentComplete: 100 }));
  });

  it('resolves with previous after the timeout when every reading fails', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => problem(HTTP_STATUS.unavailable)),
    );

    const timeoutMs = 3000;
    const result = settle(watchProgress(challengeId, previous, { timeoutMs }));
    await vi.advanceTimersByTimeAsync(timeoutMs);

    expect(result.value).toBe(previous);
  });

  it('resolves with previous at once when the signal aborts, and reads no more', async () => {
    const fetch = vi.fn(async () => json(previous));
    vi.stubGlobal('fetch', fetch);
    const controller = new AbortController();

    const result = settle(watchProgress(challengeId, previous, { signal: controller.signal }));
    await vi.advanceTimersByTimeAsync(WATCH_INTERVAL_MS);
    controller.abort();
    await vi.advanceTimersByTimeAsync(0);

    expect(result.value).toBe(previous);
    await vi.advanceTimersByTimeAsync(WATCH_TIMEOUT_MS);
    expect(fetch).toHaveBeenCalledTimes(1);
  });

  it('reads nothing when the signal has already aborted', async () => {
    const fetch = vi.fn(async () => json(previous));
    vi.stubGlobal('fetch', fetch);
    const controller = new AbortController();
    controller.abort();

    const result = settle(watchProgress(challengeId, previous, { signal: controller.signal }));
    await vi.advanceTimersByTimeAsync(LONG_AFTER_MS);

    expect(result.value).toBe(previous);
    expect(fetch).not.toHaveBeenCalled();
  });
});

describe('leaderboardRows', () => {
  const leaderboard: Leaderboard = {
    challengeId: challengeId,
    results: 'live',
    finalOn: '2027-01-11',
    teams: [
      { teamId: 't1', ranked: true, rank: 1, percentComplete: 33, score: 1, participants: 3 },
      { teamId: 't9', ranked: true, rank: 2, percentComplete: 0, score: 0, participants: 4 },
      { teamId: 't2', ranked: false, rank: null, percentComplete: null, score: null, participants: null },
    ],
  };
  const teams = [
    { id: 't1', name: 'Platform Engineering' },
    { id: 't2', name: 'Finance' },
  ];

  it('adds team names in the service order, and "Unknown team" for a team not in the list', () => {
    expect(leaderboardRows(leaderboard, teams)).toEqual([
      {
        teamId: 't1',
        teamName: 'Platform Engineering',
        ranked: true,
        rank: 1,
        percentComplete: 33,
        score: 1,
        participants: 3,
      },
      { teamId: 't9', teamName: 'Unknown team', ranked: true, rank: 2, percentComplete: 0, score: 0, participants: 4 },
      {
        teamId: 't2',
        teamName: 'Finance',
        ranked: false,
        rank: null,
        percentComplete: null,
        score: null,
        participants: null,
      },
    ]);
  });

  it('returns no rows for an empty leaderboard', () => {
    expect(leaderboardRows({ ...leaderboard, teams: [] }, teams)).toEqual([]);
  });

  it('describes the own team for the dashboard card', () => {
    const rows = leaderboardRows(leaderboard, teams);
    expect(ownTeamLine(rows, 't1')).toBe('Your team: rank 1 of 2, 33%');
    expect(ownTeamLine(rows, 't2')).toBe('Your team: not enough participants yet');
    expect(ownTeamLine(rows, 'other')).toBeNull();
  });

  it('writes the progress line with the target', () => {
    expect(progressText(progress({ countedDays: 1, percentComplete: 50 }), 2)).toBe('1 of 2 days');
    expect(progressText(progress({ countedDays: 0, percentComplete: 0 }), 1)).toBe('0 of 1 day');
  });
});
