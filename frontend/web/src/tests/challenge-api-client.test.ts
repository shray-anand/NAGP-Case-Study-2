// The Challenge client (specs/005-challenges-leaderboards-badges contracts/web-routes.md "API client").
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import { ApiProblem } from '#lib/core/errors.ts';
import { challengeApi } from '#lib/api/challenge.ts';
import { session } from '#lib/session/session.svelte.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { OK_STATUS } from './constants.ts';

const challengeId = '0193f1a0-0000-7000-8000-000000000001';
const today = '2026-12-03';

const challenge = {
  id: challengeId,
  name: 'January Move',
  description: null,
  activityType: 'exercise',
  startDate: today,
  endDate: '2027-01-01',
  target: 2,
  status: 'active',
  lastDayToJoin: '2026-12-31',
  joined: false,
  canJoin: true,
};

describe('challenge client', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
  });

  afterEach(() => vi.unstubAllGlobals());

  it('lists with today, a repeated status and the other filters, leaving empty ones out', async () => {
    const fetch = stubFetch(json({ items: [], page: 1, pageSize: 20, total: 0 }));

    await challengeApi.list({
      today: today,
      status: ['upcoming', 'active'],
      activityType: '',
      from: '2026-12-01',
      to: '',
      page: 2,
      pageSize: 20,
    });

    expect(call(fetch, 0).url).toBe(
      `/api/challenges?today=${today}&status=upcoming&status=active&from=2026-12-01&page=2&pageSize=20`,
    );
    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBe(`Bearer ${session.accessToken}`);
  });

  it('sends joined as true or false, and leaves it out when unset', async () => {
    const fetch = stubFetch(
      json({ items: [], page: 1, pageSize: 20, total: 0 }),
      json({ items: [], page: 1, pageSize: 20, total: 0 }),
      json({ items: [], page: 1, pageSize: 20, total: 0 }),
    );

    await challengeApi.list({ today: today, joined: true, status: ['active'] });
    await challengeApi.list({ today: today, joined: false });
    await challengeApi.list({ today: today });

    expect(call(fetch, 0).url).toBe(`/api/challenges?today=${today}&status=active&joined=true`);
    expect(call(fetch, 1).url).toBe(`/api/challenges?today=${today}&joined=false`);
    expect(call(fetch, 2).url).toBe(`/api/challenges?today=${today}`);
  });

  it('creates with POST, the body and today in the query', async () => {
    const fetch = stubFetch(json(challenge, HTTP_STATUS.created));
    const body = {
      name: 'January Move',
      description: null,
      activityType: 'exercise' as const,
      startDate: today,
      endDate: '2027-01-01',
      target: 2,
    };

    const created = await challengeApi.create(body, today);

    expect(created.id).toBe(challengeId);
    expect(call(fetch, 0).url).toBe(`/api/challenges?today=${today}`);
    expect(call(fetch, 0).init.method).toBe('POST');
    expect(JSON.parse(String(call(fetch, 0).init.body))).toEqual(body);
  });

  it('reads one challenge with today', async () => {
    const fetch = stubFetch(json(challenge));

    expect((await challengeApi.get(challengeId, today)).name).toBe('January Move');
    expect(call(fetch, 0).url).toBe(`/api/challenges/${challengeId}?today=${today}`);
  });

  it('deletes with DELETE and resolves on 204', async () => {
    const fetch = stubFetch(new Response(null, { status: 204 }));

    await expect(challengeApi.remove(challengeId)).resolves.toBeUndefined();
    expect(call(fetch, 0).url).toBe(`/api/challenges/${challengeId}`);
    expect(call(fetch, 0).init.method).toBe('DELETE');
  });

  it('turns a delete refused with 409 into a problem with its detail', async () => {
    stubFetch(problem(HTTP_STATUS.conflict, { detail: "People have joined this challenge, so it can't be deleted." }));

    const error = (await challengeApi.remove(challengeId).catch((e: unknown) => e)) as ApiProblem;

    expect(error).toBeInstanceOf(ApiProblem);
    expect(error.status).toBe(HTTP_STATUS.conflict);
  });

  it('joins with PUT on the enrollment and today, and tells 201 from 200', async () => {
    const enrollment = { challengeId: challengeId, joinedOn: today };
    const fetch = stubFetch(json(enrollment, HTTP_STATUS.created), json(enrollment, OK_STATUS));

    expect(await challengeApi.join(challengeId, today)).toEqual({ enrollment, created: true });
    expect(await challengeApi.join(challengeId, today)).toEqual({ enrollment, created: false });
    expect(call(fetch, 0).url).toBe(`/api/challenges/${challengeId}/enrollment?today=${today}`);
    expect(call(fetch, 0).init.method).toBe('PUT');
  });

  it('turns a closed join into a problem with the detail', async () => {
    stubFetch(problem(HTTP_STATUS.conflict, { detail: 'The target can no longer be reached in the days left.' }));

    const error = (await challengeApi.join(challengeId, today).catch((e: unknown) => e)) as ApiProblem;

    expect(error.status).toBe(HTTP_STATUS.conflict);
    expect(error.detail).toBe('The target can no longer be reached in the days left.');
  });

  it("reads the caller's own progress without today", async () => {
    const fetch = stubFetch(json({ challengeId: challengeId, countedDays: 1, percentComplete: 50 }));

    expect(await challengeApi.getProgress(challengeId)).toEqual({
      challengeId: challengeId,
      countedDays: 1,
      percentComplete: 50,
    });
    expect(call(fetch, 0).url).toBe(`/api/challenges/${challengeId}/progress`);
  });

  it('reads the leaderboard with today', async () => {
    const fetch = stubFetch(json({ challengeId: challengeId, results: 'live', finalOn: '2027-01-11', teams: [] }));

    expect((await challengeApi.getLeaderboard(challengeId, today)).results).toBe('live');
    expect(call(fetch, 0).url).toBe(`/api/challenges/${challengeId}/leaderboard?today=${today}`);
  });

  it('marks a 503 on progress as unavailable', async () => {
    stubFetch(problem(HTTP_STATUS.unavailable, { detail: 'Progress is temporarily unavailable. Try again.' }));

    const error = (await challengeApi.getProgress(challengeId).catch((e: unknown) => e)) as ApiProblem;

    expect(error.isUnavailable).toBe(true);
  });

  it("reads the caller's badges", async () => {
    const fetch = stubFetch(
      json({ badges: [{ badgeId: 'first-step', name: 'First step', description: 'x', earnedOn: null }] }),
    );

    expect((await challengeApi.getBadges()).badges.length).toBe(1);
    expect(call(fetch, 0).url).toBe('/api/challenges/badges');
  });
});
