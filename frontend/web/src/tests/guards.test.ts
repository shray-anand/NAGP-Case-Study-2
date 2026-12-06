// The route guards (FR-031, research R11). They are a convenience: the services enforce access.
import { isRedirect } from '@sveltejs/kit';
import { beforeEach, describe, expect, it } from 'vitest';
import { session } from '#lib/session/session.svelte.ts';
import { load as appGuard } from '../routes/(app)/+layout';
import { load as adminGuard } from '../routes/(app)/admin/+layout';
import { load as publicGuard } from '../routes/(public)/+layout';
import { inMinutes, sessionResponse } from './support';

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

const event = (path: string) => ({ url: new URL(`http://localhost${path}`) }) as never;

describe('(app) guard', () => {
  beforeEach(() => session.signOut());

  it('sends a visitor without a session to sign-in with the path and query', async () => {
    expect(await redirectOf(() => appGuard(event('/admin/users?role=manager')))).toBe(
      '/signin?returnTo=%2Fadmin%2Fusers%3Frole%3Dmanager',
    );
  });

  it('sends an expired session to sign-in and clears it', async () => {
    session.signIn(sessionResponse({}, inMinutes(-1)));

    expect(await redirectOf(() => appGuard(event('/')))).toBe('/signin?returnTo=%2F');
    expect(session.accessToken).toBeNull();
  });

  it('lets a valid session through', async () => {
    session.signIn(sessionResponse());

    expect(await redirectOf(() => appGuard(event('/')))).toBeNull();
  });
});

describe('(public) guard', () => {
  beforeEach(() => session.signOut());

  it('sends a signed-in user to the dashboard', async () => {
    session.signIn(sessionResponse());

    expect(await redirectOf(() => publicGuard(event('/signin')))).toBe('/');
  });

  it('shows sign-in to a visitor', async () => {
    expect(await redirectOf(() => publicGuard(event('/signin')))).toBeNull();
  });
});

describe('admin guard on /admin/challenges (specs/005 US1)', () => {
  beforeEach(() => session.signOut());

  const adminEvent = (path: string) => ({ url: new URL(`http://localhost${path}`), parent: async () => ({}) }) as never;

  it.each(['employee', 'manager'])('sends a %s to the dashboard', async (role) => {
    session.signIn(sessionResponse({ role, ...(role === 'manager' ? { managed_team_id: 'team-1' } : {}) }));

    expect(await redirectOf(() => adminGuard(adminEvent('/admin/challenges')))).toBe('/');
  });

  it('lets an administrator through', async () => {
    session.signIn(sessionResponse({ role: 'admin' }));

    expect(await redirectOf(() => adminGuard(adminEvent('/admin/challenges')))).toBeNull();
  });
});
