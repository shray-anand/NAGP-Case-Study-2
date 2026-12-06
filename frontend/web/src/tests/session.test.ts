// The session module (data-model.md section 9 AppSession, research R11).
import { beforeEach, describe, expect, it } from 'vitest';
import { STORAGE_KEY } from '#lib/session/constants.ts';
import { Session } from '#lib/session/session.svelte.ts';
import { decodeClaims } from '#lib/session/claims.ts';
import { account, inMinutes, makeToken, sessionResponse } from './support';
import { SESSION_MINUTES } from './constants.ts';

describe('session', () => {
  beforeEach(() => sessionStorage.clear());

  it('stores the token, expiry and decoded claims on sign-in', () => {
    const s = new Session(sessionStorage);
    const response = sessionResponse({ sub: 'u-9', role: 'manager', team_id: 't-1', managed_team_id: 't-2' });

    s.signIn(response);

    expect(s.accessToken).toBe(response.accessToken);
    expect(s.expiresAt).toBe(response.expiresAt);
    expect(s.userId).toBe('u-9');
    expect(s.role).toBe('manager');
    expect(s.teamId).toBe('t-1');
    expect(s.managedTeamId).toBe('t-2');
    expect(s.isValid).toBe(true);
    expect(JSON.parse(sessionStorage.getItem(STORAGE_KEY)!)).toMatchObject({ userId: 'u-9', role: 'manager' });
  });

  it('keeps no managed team for other roles', () => {
    const s = new Session(sessionStorage);

    s.signIn(sessionResponse({ role: 'employee', managed_team_id: 't-2' }));

    expect(s.managedTeamId).toBeNull();
  });

  it('adds the display name and team name from GET /me', () => {
    const s = new Session(sessionStorage);
    s.signIn(sessionResponse());

    s.setProfile(account());

    expect(s.displayName).toBe('Ana Smith');
    expect(s.teamName).toBe('Platform Engineering');
    expect(JSON.parse(sessionStorage.getItem(STORAGE_KEY)!)).toMatchObject({
      displayName: 'Ana Smith',
      teamName: 'Platform Engineering',
    });
  });

  it('restores a stored session when the app starts', () => {
    const first = new Session(sessionStorage);
    first.signIn(sessionResponse({ role: 'admin' }));
    first.setProfile(account({ displayName: 'Administrator' }));

    const restored = new Session(sessionStorage);

    expect(restored.isValid).toBe(true);
    expect(restored.role).toBe('admin');
    expect(restored.displayName).toBe('Administrator');
  });

  it('discards a corrupt entry', () => {
    sessionStorage.setItem(STORAGE_KEY, '{not json');

    const s = new Session(sessionStorage);

    expect(s.accessToken).toBeNull();
    expect(sessionStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it('discards an entry with the wrong shape', () => {
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ accessToken: 'x', role: 'boss' }));

    const s = new Session(sessionStorage);

    expect(s.accessToken).toBeNull();
    expect(sessionStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it('discards an expired entry', () => {
    const first = new Session(sessionStorage);
    first.signIn(sessionResponse({}, inMinutes(-1)));

    const restored = new Session(sessionStorage);

    expect(restored.accessToken).toBeNull();
    expect(sessionStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it('is no longer valid once the expiry passes', () => {
    let now = Date.now();
    const s = new Session(sessionStorage, () => now);
    const validForMs = 1000;
    s.signIn(sessionResponse({}, new Date(now + validForMs).toISOString()));
    expect(s.isValid).toBe(true);

    now += validForMs * 2;

    expect(s.isValid).toBe(false);
  });

  it('forgets everything on sign-out', () => {
    const s = new Session(sessionStorage);
    s.signIn(sessionResponse());
    s.setProfile(account());

    s.signOut();

    expect([s.accessToken, s.role, s.displayName, s.teamName]).toEqual([null, null, null, null]);
    expect(s.isValid).toBe(false);
    expect(sessionStorage.getItem(STORAGE_KEY)).toBeNull();
  });

  it('works without storage', () => {
    const s = new Session(null);

    s.signIn(sessionResponse());

    expect(s.isValid).toBe(true);
  });

  it('rejects a token it cannot read', () => {
    const s = new Session(sessionStorage);

    expect(() =>
      s.signIn({ accessToken: 'garbage', tokenType: 'Bearer', expiresAt: inMinutes(SESSION_MINUTES) }),
    ).toThrow();
    expect(decodeClaims(makeToken({ role: 'boss' }))).toBeNull();
  });
});
