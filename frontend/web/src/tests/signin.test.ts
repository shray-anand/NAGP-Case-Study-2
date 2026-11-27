// The sign-in page (US1-1, US1-4, US1-5, FR-036).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/signin') },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import SignIn from '../routes/(public)/signin/+page.svelte';
import { session } from '#lib/session.svelte.ts';
import { account, call, json, problem, sessionResponse, stubFetch } from './support';

const GENERIC = 'The email address or password is incorrect, or sign-in is temporarily blocked. Try again later.';

async function submit(email: string, password: string) {
  await fireEvent.input(screen.getByLabelText('Email address'), { target: { value: email } });
  await fireEvent.input(screen.getByLabelText('Password'), { target: { value: password } });
  await fireEvent.click(screen.getByRole('button', { name: 'Sign in' }));
}

describe('sign-in page', () => {
  beforeEach(() => {
    session.signOut();
    goto.mockReset();
    page.url = new URL('http://localhost/signin');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('stores the session, loads the account and goes to a safe returnTo', async () => {
    page.url = new URL('http://localhost/signin?returnTo=%2Fadmin%2Fusers%3Frole%3Dmanager');
    const fetch = stubFetch(json(sessionResponse({ role: 'admin' })), json(account({ displayName: 'Administrator' })));
    render(SignIn);

    await submit('admin@teampulse.local', 'correct horse battery');

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/admin/users?role=manager', { replace: true }));
    expect(JSON.parse(String(call(fetch, 0).init.body))).toEqual({ email: 'admin@teampulse.local', password: 'correct horse battery' });
    expect(call(fetch, 1).url).toBe('/api/identity/me');
    expect(session.role).toBe('admin');
    expect(session.displayName).toBe('Administrator');
  });

  it.each([null, '//evil.example', 'https://evil.example'])('goes to / when returnTo is %s', async (returnTo) => {
    page.url = new URL(`http://localhost/signin${returnTo === null ? '' : `?returnTo=${encodeURIComponent(returnTo)}`}`);
    stubFetch(json(sessionResponse()), json(account()));
    render(SignIn);

    await submit('ana@example.test', 'password');

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/', { replace: true }));
  });

  it('shows each field error under its field and in the summary', async () => {
    stubFetch(problem(400, { errors: { email: ['Enter a valid email address.'], password: ['Enter your password.'] } }));
    render(SignIn);

    await submit('nope', '');

    await waitFor(() => expect(document.getElementById('email-error')?.textContent).toBe('Enter a valid email address.'));
    expect(document.getElementById('password-error')?.textContent).toBe('Enter your password.');
    const summary = screen.getByRole('alert');
    expect(summary.textContent).toContain('Email address: Enter a valid email address.');
    expect(summary.textContent).toContain('Password: Enter your password.');
    expect(screen.getByLabelText('Email address').getAttribute('aria-describedby')).toBe('email-error');
    expect(session.accessToken).toBeNull();
  });

  it('shows the generic message for a 401, never the problem body, and stores no session', async () => {
    stubFetch(problem(401, { detail: 'something the server said' }));
    render(SignIn);

    await submit('ana@example.test', 'wrong');

    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain(GENERIC));
    expect(screen.queryByText(/something the server said/)).toBeNull();
    expect(session.accessToken).toBeNull();
    expect(goto).not.toHaveBeenCalled();
  });
});
