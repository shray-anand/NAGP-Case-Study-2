// The Habit and Event Tracking client additions (specs/003-habits-activity-logging research R13).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import { ApiProblem } from '#lib/core/errors.ts';
import { GENERIC_ERROR, HTTP_STATUS } from '#lib/core/constants.ts';
import { habitApi } from '#lib/api/habit.ts';
import { trackingApi } from '#lib/api/tracking.ts';
import { allOwnHabits } from '#lib/habits/load.ts';
import { session } from '#lib/session/session.svelte.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';

const page = (items: unknown[], total: number, pageNumber = 1) =>
  json({ items, page: pageNumber, pageSize: 100, total });

describe('habit and tracking client', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
  });

  afterEach(() => vi.unstubAllGlobals());

  it('repeats status in the habit list query and leaves empty filters out', async () => {
    const fetch = stubFetch(page([], 0));

    await habitApi.listOwnHabits({ q: '', activityType: 'sleep', status: ['active', 'archived'], page: 2 });

    expect(call(fetch, 0).url).toBe('/api/habits?activityType=sleep&status=active&status=archived&page=2');
    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBe(`Bearer ${session.accessToken}`);
  });

  it('logs a day with PUT on the habit and date', async () => {
    const fetch = stubFetch(json({ id: 'e-1' }, HTTP_STATUS.created));

    await trackingApi.logActivity('habit-1', '2026-11-28', { status: 'done' });

    expect(call(fetch, 0).url).toBe('/api/tracking/habits/habit-1/entries/2026-11-28');
    expect(call(fetch, 0).init.method).toBe('PUT');
    expect(call(fetch, 0).init.body).toBe('{"status":"done"}');
  });

  it('maps a 503 to an unavailable problem with the generic message', async () => {
    stubFetch(problem(HTTP_STATUS.unavailable, { detail: "Couldn't check the habit right now. Try again." }));

    const error = (await trackingApi
      .logActivity('habit-1', '2026-11-28', { status: 'done' })
      .catch((e: unknown) => e)) as ApiProblem;

    expect(error).toBeInstanceOf(ApiProblem);
    expect(error.isUnavailable).toBe(true);
    expect(error.detail).toBe(GENERIC_ERROR);
  });

  it('is not unavailable for other statuses', async () => {
    stubFetch(problem(HTTP_STATUS.conflict, { detail: 'This habit is no longer active.' }));

    const error = (await trackingApi
      .logActivity('habit-1', '2026-11-28', { status: 'done' })
      .catch((e: unknown) => e)) as ApiProblem;

    expect(error.isUnavailable).toBe(false);
    expect(error.detail).toBe('This habit is no longer active.');
  });

  it('reads every page of the caller own habits', async () => {
    const habit = (id: string) => ({ id });
    const total = 3;
    const fetch = stubFetch(page([habit('a'), habit('b')], total), page([habit('c')], total, 2));

    const habits = await allOwnHabits(['active', 'completed', 'archived']);

    expect(habits.map((h) => h.id)).toEqual(['a', 'b', 'c']);
    expect(call(fetch, 1).url).toBe('/api/habits?status=active&status=completed&status=archived&page=2&pageSize=100');
  });

  // specs/004-event-pipeline-streaks contracts/web-routes.md.
  it('reads one habit streak for the given day', async () => {
    const fetch = stubFetch(json({ habitId: 'habit-1', currentStreak: 3, longestStreak: 7 }));

    const streak = await trackingApi.getStreak('habit-1', '2026-11-30');

    expect(streak).toEqual({ habitId: 'habit-1', currentStreak: 3, longestStreak: 7 });
    expect(call(fetch, 0).url).toBe('/api/tracking/habits/habit-1/streak?today=2026-11-30');
    expect(call(fetch, 0).init.method).toBe('GET');
    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBe(`Bearer ${session.accessToken}`);
  });

  it('lists streaks with today, page and page size, leaving out what is not given', async () => {
    const fetch = stubFetch(page([], 0), page([], 0));

    await trackingApi.listStreaks({ today: '2026-11-30', page: 2, pageSize: 100 });
    await trackingApi.listStreaks({ today: '2026-11-30' });

    expect(call(fetch, 0).url).toBe('/api/tracking/streaks?today=2026-11-30&page=2&pageSize=100');
    expect(call(fetch, 1).url).toBe('/api/tracking/streaks?today=2026-11-30');
  });

  it('maps a streak 503 to an unavailable problem', async () => {
    stubFetch(problem(HTTP_STATUS.unavailable, { title: 'Streaks unavailable' }));

    const error = (await trackingApi.listStreaks({ today: '2026-11-30' }).catch((e: unknown) => e)) as ApiProblem;

    expect(error).toBeInstanceOf(ApiProblem);
    expect(error.isUnavailable).toBe(true);
  });
});
