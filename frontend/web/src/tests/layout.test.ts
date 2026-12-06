// The app shell (US4-3, US1-6, US1-8, research R10): header, navigation with its Menu disclosure,
// and main region, plus the not-found page.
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
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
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
    session.setProfile(
      account({ displayName: 'Administrator', role: 'admin', team: { id: 't', name: 'Administration' } }),
    );

    render(Layout, { props: { children } });

    const header = screen.getByRole('banner');
    expect(header.textContent).toContain('Administrator');
    expect(header.textContent).toContain('admin');
    expect(header.textContent).toContain('Administration');
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect([...nav.querySelectorAll('a')].map((a) => a.textContent)).toEqual([
      'Home',
      'Habits',
      'Challenges',
      'Analytics',
      'Team view',
      'Administration',
    ]);
    expect(screen.getByRole('button', { name: 'Sign out' })).toBeTruthy();
  });

  it('folds the links behind a Menu disclosure that names the list it controls (R10)', async () => {
    session.signIn(sessionResponse({ role: 'employee' }));
    const { container } = render(Layout, { props: { children } });

    const menu = screen.getByRole('button', { name: 'Menu' });
    const list = document.getElementById(menu.getAttribute('aria-controls')!)!;
    expect(list.closest('nav')?.getAttribute('aria-label')).toBe('Main');
    expect(menu.getAttribute('aria-expanded')).toBe('false');
    expect(list.classList.contains('open')).toBe(false);

    await fireEvent.click(menu);
    expect(menu.getAttribute('aria-expanded')).toBe('true');
    expect(list.classList.contains('open')).toBe(true);

    await fireEvent.click(screen.getByRole('link', { name: 'Habits' }));
    expect(menu.getAttribute('aria-expanded')).toBe('false');
    await expectNoSeriousViolations(container);
  });

  it('shows an employee Home, Habits, Challenges and Analytics, not Team view or Administration', () => {
    session.signIn(sessionResponse({ role: 'employee' }));

    render(Layout, { props: { children } });

    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect([...nav.querySelectorAll('a')].map((a) => a.textContent)).toEqual([
      'Home',
      'Habits',
      'Challenges',
      'Analytics',
    ]);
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
  it('shows the not-found message for a 404', async () => {
    const { container } = render(ErrorPage);

    expect((await screen.findByRole('heading', { level: 1 })).textContent).toBe('Page not found');
    expect(screen.getByRole('link', { name: 'Go to the home page' }).getAttribute('href')).toBe('/');
    await expectNoSeriousViolations(container);
  });
});
