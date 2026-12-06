// The team view's guard (specs/006-insights-manager-view contracts/web-routes.md "Guard"). A
// convenience only: the Insight service refuses every team a caller may not read.
import { isRedirect } from '@sveltejs/kit';
import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '#lib/session/session.svelte.ts';
import { load as managerGuard } from '../routes/(app)/manager/+layout';
import { sessionResponse } from './support';

async function redirectOf(run: () => unknown): Promise<string | null> {
  try {
    await run();
    return null;
  } catch (error) {
    if (isRedirect(error)) {
      return error.location;
    }
    throw error;
  }
}

const event = { url: new URL('http://localhost/manager'), parent: async () => ({}) } as never;

describe('manager guard', () => {
  beforeEach(() => session.signOut());

  it('sends an employee to their own analytics', async () => {
    session.signIn(sessionResponse({ role: 'employee' }));

    expect(await redirectOf(() => managerGuard(event))).toBe('/analytics');
  });

  it.each([
    ['manager', { managed_team_id: 'team-1' }],
    ['admin', {}],
  ])('lets a %s through', async (role, claims) => {
    session.signIn(sessionResponse({ role, ...claims }));

    expect(await redirectOf(() => managerGuard(event))).toBeNull();
  });
});
