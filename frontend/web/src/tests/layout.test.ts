// The app shell (US4-3, US1-6, US1-8): header, navigation and main region, plus the not-found page.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { createRawSnippet } from 'svelte';
import { beforeEach, describe, expect, it, vi } from 'vitest';

const { goto } = vi.hoisted(() => ({ goto: vi.fn() }));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({
  page: { status: 404, error: { message: 'Not Found' }, url: new URL('http://localhost/does-not-exist') },
}));

import Layout from '../routes/+layout.svelte';
import ErrorPage from '../routes/+error.svelte';
import { session } from '#lib/session.svelte.ts';
import { account, sessionResponse } from './support';

const children = createRawSnippet(() => ({ render: () => '<p>page content</p>' }));

describe('root layout', () => {
  beforeEach(() => {
    session.signOut();
    goto.mockReset();
  });

  it('shows only the product name when signed out', () => {
    render(Layout, { props: { children } });

    const header = screen.getByRole('banner');
    expect(header.textContent?.trim()).toBe('TeamPulse');
    expect(screen.queryByRole('navigation', { name: 'Main' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Sign out' })).toBeNull();
    expect(screen.getByRole('main').textContent).toContain('page content');
  });

  it('shows the display name, role, team, navigation and sign-out when signed in', () => {
    session.signIn(sessionResponse({ role: 'admin' }));
    session.setProfile(account({ displayName: 'Administrator', role: 'admin', team: { id: 't', name: 'Administration' } }));

    render(Layout, { props: { children } });

    const header = screen.getByRole('banner');
    expect(header.textContent).toContain('Administrator');
    expect(header.textContent).toContain('admin');
    expect(header.textContent).toContain('Administration');
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect([...nav.querySelectorAll('a')].map((a) => a.textContent)).toEqual(['Home', 'Habits', 'Challenges', 'Analytics', 'Team view', 'Administration']);
    expect(screen.getByRole('button', { name: 'Sign out' })).toBeTruthy();
  });

  it('shows an employee Home, Habits, Challenges and Analytics, not Team view or Administration', () => {
    session.signIn(sessionResponse({ role: 'employee' }));

    render(Layout, { props: { children } });

    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect([...nav.querySelectorAll('a')].map((a) => a.textContent)).toEqual(['Home', 'Habits', 'Challenges', 'Analytics']);
  });

  it('signs out and replaces the history entry with sign-in', async () => {
    session.signIn(sessionResponse());
    render(Layout, { props: { children } });

    await fireEvent.click(screen.getByRole('button', { name: 'Sign out' }));

    expect(session.accessToken).toBeNull();
    await waitFor(() => expect(goto).toHaveBeenCalledWith('/signin', { replace: true }));
    expect(screen.queryByRole('button', { name: 'Sign out' })).toBeNull();
  });
});

describe('error page', () => {
  it('shows the not-found message for a 404', () => {
    render(ErrorPage);

    expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Page not found');
    expect(screen.getByRole('link', { name: 'Go to the home page' }).getAttribute('href')).toBe('/');
  });
});
