// The API client: bearer header, the 401 rule (FR-035) and problem parsing (FR-036).
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto } = vi.hoisted(() => ({ goto: vi.fn() }));
vi.mock('$app/navigation', () => ({ goto }));

import { ApiProblem } from '#lib/core/errors.ts';
import { GENERIC_ERROR, HTTP_STATUS } from '#lib/core/constants.ts';
import { identityApi } from '#lib/api/identity.ts';
import { session } from '#lib/session/session.svelte.ts';
import { account, call, json, problem, sessionResponse, stubFetch } from './support';

describe('API client', () => {
  beforeEach(() => {
    session.signOut();
    goto.mockReset();
    history.replaceState(null, '', '/admin/users?role=manager');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('sends the session token as a bearer header', async () => {
    session.signIn(sessionResponse());
    const fetch = stubFetch(json(account()));

    await identityApi.me();

    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBe(`Bearer ${session.accessToken}`);
    expect(call(fetch, 0).url).toBe('/api/identity/me');
  });

  it('does not send the token to sign-in', async () => {
    session.signIn(sessionResponse());
    const fetch = stubFetch(json(sessionResponse()));

    await identityApi.signIn({ email: 'a@b.c', password: 'x' });

    expect(new Headers(call(fetch, 0).init.headers).get('authorization')).toBeNull();
  });

  it('clears the session and goes to sign-in with returnTo on a 401 to a request that carried the token', async () => {
    session.signIn(sessionResponse({ role: 'admin' }));
    stubFetch(problem(HTTP_STATUS.unauthorized));

    await expect(identityApi.adminListUsers({})).rejects.toBeInstanceOf(ApiProblem);

    expect(session.accessToken).toBeNull();
    expect(goto).toHaveBeenCalledWith('/signin?returnTo=%2Fadmin%2Fusers%3Frole%3Dmanager', { replace: true });
  });

  it('treats a 401 from sign-in as a failed sign-in, not an ended session', async () => {
    stubFetch(problem(HTTP_STATUS.unauthorized, { detail: 'The email address or password is incorrect.' }));

    const error = await identityApi.signIn({ email: 'a@b.c', password: 'x' }).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiProblem);
    expect((error as ApiProblem).status).toBe(HTTP_STATUS.unauthorized);
    expect(goto).not.toHaveBeenCalled();
  });

  it('parses field errors and the correlation ID from a validation problem', async () => {
    stubFetch(
      problem(HTTP_STATUS.badRequest, {
        errors: { email: ['Enter a valid email address.'], password: ['Enter your password.'] },
      }),
    );

    const error = (await identityApi.signIn({ email: '', password: '' }).catch((e: unknown) => e)) as ApiProblem;

    expect(error.status).toBe(HTTP_STATUS.badRequest);
    expect(error.fieldErrors).toEqual({ email: ['Enter a valid email address.'], password: ['Enter your password.'] });
    expect(error.correlationId).toBe('corr-123');
  });

  it('uses the detail of other problems', async () => {
    session.signIn(sessionResponse({ role: 'admin' }));
    stubFetch(problem(HTTP_STATUS.conflict, { detail: 'A team with this name already exists.' }));

    const error = (await identityApi.adminCreateTeam({ name: 'x' }).catch((e: unknown) => e)) as ApiProblem;

    expect(error.displayMessage).toBe('A team with this name already exists.');
  });

  it('gives a generic message with the correlation ID for server errors', async () => {
    stubFetch(problem(HTTP_STATUS.serverError, { detail: 'internal details' }));

    const error = (await identityApi.listTeams().catch((e: unknown) => e)) as ApiProblem;

    expect(error.detail).toBe(GENERIC_ERROR);
    expect(error.displayMessage).toBe(`${GENERIC_ERROR} (Reference: corr-123)`);
  });

  it('gives a generic message for network failures', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => Promise.reject(new TypeError('Failed to fetch'))),
    );

    const error = (await identityApi.listTeams().catch((e: unknown) => e)) as ApiProblem;

    expect(error.status).toBe(0);
    expect(error.detail).toBe(GENERIC_ERROR);
  });

  it('builds the query string and leaves out empty filters', async () => {
    session.signIn(sessionResponse({ role: 'admin' }));
    const fetch = stubFetch(json({ items: [], page: 2, pageSize: 20, total: 0 }));

    await identityApi.adminListUsers({ role: 'manager', teamId: '', page: 2 });

    expect(call(fetch, 0).url).toBe('/api/identity/admin/users?role=manager&page=2');
  });
});
