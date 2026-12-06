// The Insight client (specs/006-insights-manager-view contracts/web-routes.md "API client").
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import { ApiProblem } from '#lib/core/errors.ts';
import { insightApi } from '#lib/api/insight.ts';
import { session } from '#lib/session/session.svelte.ts';
import { call, json, problem, sessionResponse, stubFetch } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';

const teamId = '0193f1a0-0000-7000-8000-000000000002';

describe('insight client', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
  });

  afterEach(() => vi.unstubAllGlobals());

  it('reads own analytics with today, from and to, leaving out an unset type', async () => {
    const fetch = stubFetch(json({}), json({}));

    await insightApi.getMine({ today: '2026-12-04', from: '2026-11-05', to: '2026-12-04' });
    await insightApi.getMine({ today: '2026-12-04', from: '2026-11-28', to: '2026-12-04', activityType: 'sleep' });

    expect(call(fetch, 0).url).toBe('/api/insights/me?today=2026-12-04&from=2026-11-05&to=2026-12-04');
    expect(call(fetch, 1).url).toBe(
      '/api/insights/me?today=2026-12-04&from=2026-11-28&to=2026-12-04&activityType=sleep',
    );
    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBe(`Bearer ${session.accessToken}`);
  });

  it('reads a team by its ID, and turns a 403 into an ApiProblem', async () => {
    const fetch = stubFetch(
      json({}),
      problem(HTTP_STATUS.forbidden, { detail: "You can't view this team's analytics." }),
    );

    await insightApi.getTeam(teamId, {
      today: '2026-12-04',
      from: '2026-12-01',
      to: '2026-12-04',
      activityType: 'exercise',
    });
    const refused = await insightApi
      .getTeam(teamId, { today: '2026-12-04', from: '2026-12-01', to: '2026-12-04' })
      .catch((e: unknown) => e);

    expect(call(fetch, 0).url).toBe(
      `/api/insights/teams/${teamId}?today=2026-12-04&from=2026-12-01&to=2026-12-04&activityType=exercise`,
    );
    expect(refused).toBeInstanceOf(ApiProblem);
    expect((refused as ApiProblem).status).toBe(HTTP_STATUS.forbidden);
    expect((refused as ApiProblem).detail).toBe("You can't view this team's analytics.");
  });
});
