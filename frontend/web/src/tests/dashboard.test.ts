// The dashboard: the "Your account" card (US5, FR-026) and "Today" with the progress ring
// (specs/003 FR-029, data-model.md section 9).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import Dashboard from '../routes/(app)/+page.svelte';
import { localToday } from '#lib/dates.ts';
import { session } from '#lib/session.svelte.ts';
import { account, entry, habit, json, method, pageOf, problem, sessionResponse, stubRoutes } from './support';

const today = localToday();

function card(): Record<string, string> {
  const dl = screen.getByRole('heading', { name: 'Your account' }).parentElement!.querySelector('dl')!;
  const terms = [...dl.querySelectorAll('dt')].map((d) => d.textContent ?? '');
  const values = [...dl.querySelectorAll('dd')].map((d) => d.textContent ?? '');
  return Object.fromEntries(terms.map((t, i) => [t, values[i]!]));
}

/** The dashboard's requests: the account, the active habits and today's entries. */
function stubDashboard(habits: unknown[], entries: unknown[], extra: Parameters<typeof stubRoutes> = [], me = account()) {
  return stubRoutes(
    ['/api/identity/me', () => json(me)],
    ['/api/habits', () => json({ items: habits, page: 1, pageSize: 100, total: habits.length })],
    [method('GET', '/api/tracking/entries'), () => pageOf(entries)],
    ...extra,
  );
}

const ring = (container: HTMLElement) => container.querySelector('tp-progress-ring')!;

describe('dashboard', () => {
  beforeEach(() => {
    session.signOut();
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the caller their own account from GET /me', async () => {
    session.signIn(sessionResponse());
    const fetch = stubDashboard([], []);

    render(Dashboard);

    await waitFor(() => expect(screen.getByText('ana@example.test')).toBeTruthy());
    expect(fetch.mock.calls.some(([url]) => String(url) === '/api/identity/me')).toBe(true);
    expect(card()).toEqual({
      'Display name': 'Ana Smith',
      'Email address': 'ana@example.test',
      Role: 'employee',
      Team: 'Platform Engineering',
    });
  });

  it('shows a manager the team they manage', async () => {
    session.signIn(sessionResponse({ role: 'manager', managed_team_id: 'team-fin' }));
    stubDashboard([], [], [], account({ role: 'manager', managedTeam: { id: 'team-fin', name: 'Finance' } }));

    render(Dashboard);

    await waitFor(() => expect(card()['Manages']).toBe('Finance'));
  });

  it('asks only for active habits and for today', async () => {
    session.signIn(sessionResponse());
    const fetch = stubDashboard([], []);

    render(Dashboard);

    await waitFor(() => expect(fetch.mock.calls.length).toBeGreaterThanOrEqual(3));
    const urls = fetch.mock.calls.map(([url]) => String(url));
    expect(urls).toContain('/api/habits?status=active&page=1&pageSize=100');
    expect(urls).toContain(`/api/tracking/entries?from=${today}&to=${today}&pageSize=100`);
  });

  it('shows 0% and a link to create a habit when there are no habits', async () => {
    session.signIn(sessionResponse());
    stubDashboard([], []);

    const { container } = render(Dashboard);

    await waitFor(() => expect(screen.getByRole('link', { name: 'Create your first habit' }).getAttribute('href')).toBe('/habits/new'));
    expect(ring(container).getAttribute('value')).toBe('0');
  });

  it('counts one done habit out of one as 100%', async () => {
    session.signIn(sessionResponse());
    stubDashboard([habit({ id: 'a' })], [entry({ habitId: 'a', activityDate: today, status: 'done' })]);

    const { container } = render(Dashboard);

    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('100'));
    expect(screen.getByText('1 of 1 active habits done today.')).toBeTruthy();
  });

  it('counts done habits out of several, ignoring missed ones', async () => {
    session.signIn(sessionResponse());
    stubDashboard(
      [habit({ id: 'a' }), habit({ id: 'b' }), habit({ id: 'c' })],
      [entry({ id: 'e1', habitId: 'a', status: 'done' }), entry({ id: 'e2', habitId: 'b', status: 'missed' })],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('33'));
  });

  it('ignores a done entry today whose habit is no longer active, so the ring stays at or below 100%', async () => {
    session.signIn(sessionResponse());
    stubDashboard(
      [habit({ id: 'a' })],
      [entry({ id: 'e1', habitId: 'a', status: 'done' }), entry({ id: 'e2', habitId: 'completed-today', status: 'done' })],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('100'));
    expect(screen.getByText('1 of 1 active habits done today.')).toBeTruthy();
  });

  it('updates the ring after Done and offers Retry after a 503', async () => {
    session.signIn(sessionResponse());
    let attempts = 0;
    stubDashboard([habit({ id: 'a' }), habit({ id: 'b' })], [], [
      [method('PUT', '/api/tracking/habits/'), () => (++attempts === 1 ? problem(503) : json(entry({ habitId: 'a', activityDate: today, status: 'done' }), 201))],
    ]);
    const { container } = render(Dashboard);
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(2));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);
    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain("Couldn't save. Try again."));
    expect(ring(container).getAttribute('value')).toBe('0');

    await fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('50'));
  });
});
