// The Challenge client (specs/005-challenges-leaderboards-badges contracts/web-routes.md "API client").
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import { ApiProblem, challengeApi } from '#lib/api/client.ts';
import { session } from '#lib/session.svelte.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';

const ID = '0193f1a0-0000-7000-8000-000000000001';
const TODAY = '2026-12-03';

const challenge = {
  id: ID,
  name: 'January Move',
  description: null,
  activityType: 'exercise',
  startDate: TODAY,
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

    await challengeApi.list({ today: TODAY, status: ['upcoming', 'active'], activityType: '', from: '2026-12-01', to: '', page: 2, pageSize: 20 });

    expect(call(fetch, 0).url).toBe(`/api/challenges?today=${TODAY}&status=upcoming&status=active&from=2026-12-01&page=2&pageSize=20`);
    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBe(`Bearer ${session.accessToken}`);
  });

  it('sends joined as true or false, and leaves it out when unset', async () => {
    const fetch = stubFetch(
      json({ items: [], page: 1, pageSize: 20, total: 0 }),
      json({ items: [], page: 1, pageSize: 20, total: 0 }),
      json({ items: [], page: 1, pageSize: 20, total: 0 }),
    );

    await challengeApi.list({ today: TODAY, joined: true, status: ['active'] });
    await challengeApi.list({ today: TODAY, joined: false });
    await challengeApi.list({ today: TODAY });

    expect(call(fetch, 0).url).toBe(`/api/challenges?today=${TODAY}&status=active&joined=true`);
    expect(call(fetch, 1).url).toBe(`/api/challenges?today=${TODAY}&joined=false`);
    expect(call(fetch, 2).url).toBe(`/api/challenges?today=${TODAY}`);
  });

  it('creates with POST, the body and today in the query', async () => {
    const fetch = stubFetch(json(challenge, 201));
    const body = { name: 'January Move', description: null, activityType: 'exercise' as const, startDate: TODAY, endDate: '2027-01-01', target: 2 };

    const created = await challengeApi.create(body, TODAY);

    expect(created.id).toBe(ID);
    expect(call(fetch, 0).url).toBe(`/api/challenges?today=${TODAY}`);
    expect(call(fetch, 0).init.method).toBe('POST');
    expect(JSON.parse(String(call(fetch, 0).init.body))).toEqual(body);
  });

  it('reads one challenge with today', async () => {
    const fetch = stubFetch(json(challenge));

    expect((await challengeApi.get(ID, TODAY)).name).toBe('January Move');
    expect(call(fetch, 0).url).toBe(`/api/challenges/${ID}?today=${TODAY}`);
  });

  it('deletes with DELETE and resolves on 204', async () => {
    const fetch = stubFetch(new Response(null, { status: 204 }));

    await expect(challengeApi.remove(ID)).resolves.toBeUndefined();
    expect(call(fetch, 0).url).toBe(`/api/challenges/${ID}`);
    expect(call(fetch, 0).init.method).toBe('DELETE');
  });

  it('turns a delete refused with 409 into a problem with its detail', async () => {
    stubFetch(problem(409, { detail: "People have joined this challenge, so it can't be deleted." }));

    const error = (await challengeApi.remove(ID).catch((e: unknown) => e)) as ApiProblem;

    expect(error).toBeInstanceOf(ApiProblem);
    expect(error.status).toBe(409);
  });

  it('joins with PUT on the enrollment and today, and tells 201 from 200', async () => {
    const enrollment = { challengeId: ID, joinedOn: TODAY };
    const fetch = stubFetch(json(enrollment, 201), json(enrollment, 200));

    expect(await challengeApi.join(ID, TODAY)).toEqual({ enrollment, created: true });
    expect(await challengeApi.join(ID, TODAY)).toEqual({ enrollment, created: false });
    expect(call(fetch, 0).url).toBe(`/api/challenges/${ID}/enrollment?today=${TODAY}`);
    expect(call(fetch, 0).init.method).toBe('PUT');
  });

  it('turns a closed join into a problem with the detail', async () => {
    stubFetch(problem(409, { detail: 'The target can no longer be reached in the days left.' }));

    const error = (await challengeApi.join(ID, TODAY).catch((e: unknown) => e)) as ApiProblem;

    expect(error.status).toBe(409);
    expect(error.detail).toBe('The target can no longer be reached in the days left.');
  });

  it('reads the caller\'s own progress without today', async () => {
    const fetch = stubFetch(json({ challengeId: ID, countedDays: 1, percentComplete: 50 }));

    expect(await challengeApi.getProgress(ID)).toEqual({ challengeId: ID, countedDays: 1, percentComplete: 50 });
    expect(call(fetch, 0).url).toBe(`/api/challenges/${ID}/progress`);
  });

  it('reads the leaderboard with today', async () => {
    const fetch = stubFetch(json({ challengeId: ID, results: 'live', finalOn: '2027-01-11', teams: [] }));

    expect((await challengeApi.getLeaderboard(ID, TODAY)).results).toBe('live');
    expect(call(fetch, 0).url).toBe(`/api/challenges/${ID}/leaderboard?today=${TODAY}`);
  });

  it('marks a 503 on progress as unavailable', async () => {
    stubFetch(problem(503, { detail: 'Progress is temporarily unavailable. Try again.' }));

    const error = (await challengeApi.getProgress(ID).catch((e: unknown) => e)) as ApiProblem;

    expect(error.isUnavailable).toBe(true);
  });

  it('reads the caller\'s badges', async () => {
    const fetch = stubFetch(json({ badges: [{ badgeId: 'first-step', name: 'First step', description: 'x', earnedOn: null }] }));

    expect((await challengeApi.getBadges()).badges.length).toBe(1);
    expect(call(fetch, 0).url).toBe('/api/challenges/badges');
  });
});
