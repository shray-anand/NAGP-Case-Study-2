// The dashboard: the "Your account" card (US5, FR-026), "Today" with the progress ring
// (specs/003 FR-029, data-model.md section 9) and the streaks (specs/004 FR-023 to FR-025,
// data-model.md section 11).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Streak } from '#lib/api/client.ts';

const { watchStreak } = vi.hoisted(() => ({ watchStreak: vi.fn() }));
vi.mock('$app/navigation', () => ({ goto: vi.fn() }));
// The real loadStreaks, and a watchStreak the tests control (its timing is covered by streaks.test.ts).
vi.mock('#lib/streaks.ts', async (importOriginal) => ({ ...(await importOriginal<typeof import('#lib/streaks.ts')>()), watchStreak }));

import Dashboard from '../routes/(app)/+page.svelte';
import { localToday } from '#lib/dates.ts';
import { session } from '#lib/session.svelte.ts';
import { account, deferred, entry, habit, json, method, pageOf, problem, sessionResponse, stubRoutes, type Route } from './support';

const today = localToday();

function card(): Record<string, string> {
  const dl = screen.getByRole('heading', { name: 'Your account' }).parentElement!.querySelector('dl')!;
  const terms = [...dl.querySelectorAll('dt')].map((d) => d.textContent ?? '');
  const values = [...dl.querySelectorAll('dd')].map((d) => d.textContent ?? '');
  return Object.fromEntries(terms.map((t, i) => [t, values[i]!]));
}

/**
 * The dashboard's requests: the account, the active habits, today's entries and the streaks (none
 * by default). `extra` routes are matched first, so they can replace the streak list.
 */
function stubDashboard(habits: unknown[], entries: unknown[], extra: Route[] = [], me = account()) {
  return stubRoutes(
    ...extra,
    ['/api/identity/me', () => json(me)],
    ['/api/habits', () => json({ items: habits, page: 1, pageSize: 100, total: habits.length })],
    [method('GET', '/api/tracking/entries'), () => pageOf(entries)],
    [method('GET', '/api/tracking/streaks'), () => pageOf([], 0, 1, 100)],
  );
}

const ring = (container: HTMLElement) => container.querySelector('tp-progress-ring')!;

const streak = (habitId: string, currentStreak: number, longestStreak: number): Streak => ({ habitId, currentStreak, longestStreak });

/** The tp-streak in the card of the habit linked as /habits/{id}: its slot, state and two values. */
function streakOf(container: HTMLElement, id: string) {
  const el = container.querySelector(`tp-habit-card[href="/habits/${id}"] > tp-streak`)!;
  return {
    slot: el.getAttribute('slot'),
    state: el.getAttribute('state'),
    current: el.getAttribute('current'),
    longest: el.getAttribute('longest'),
  };
}

const PUT_A = method('PUT', '/api/tracking/habits/a/');

describe('dashboard', () => {
  beforeEach(() => {
    session.signOut();
    watchStreak.mockReset();
    watchStreak.mockImplementation(async (_habitId: string, previous: Streak) => previous);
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

describe('dashboard streaks', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    watchStreak.mockReset();
    watchStreak.mockImplementation(async (_habitId: string, previous: Streak) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('reads the streaks once for today and shows each in its card, with zeros for a missing habit', async () => {
    const fetch = stubDashboard([habit({ id: 'a' }), habit({ id: 'b' })], [], [
      [method('GET', '/api/tracking/streaks'), () => pageOf([streak('a', 3, 5)], 1, 1, 100)],
    ]);

    const { container } = render(Dashboard);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));
    expect(streakOf(container, 'a')).toEqual({ slot: 'streak', state: 'ready', current: '3', longest: '5' });
    expect(streakOf(container, 'b')).toEqual({ slot: 'streak', state: 'ready', current: '0', longest: '0' });
    const streakCalls = fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/tracking/streaks'));
    expect(streakCalls).toEqual([`/api/tracking/streaks?today=${today}&page=1&pageSize=100`]);
  });

  it('shows loading until the streaks arrive', async () => {
    const gate = deferred<Response>();
    stubDashboard([habit({ id: 'a' })], [], [[method('GET', '/api/tracking/streaks'), () => gate.promise as unknown as Response]]);

    const { container } = render(Dashboard);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('loading'));
    gate.resolve(pageOf([streak('a', 1, 1)], 1, 1, 100));
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));
    expect(streakOf(container, 'a').current).toBe('1');
  });

  it('marks only the streaks unavailable on a 503, while the habits, ring and controls still work (FR-025)', async () => {
    stubDashboard([habit({ id: 'a' }), habit({ id: 'b' })], [entry({ habitId: 'a', activityDate: today, status: 'done' })], [
      [method('GET', '/api/tracking/streaks'), () => problem(503)],
    ]);

    const { container } = render(Dashboard);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('unavailable'));
    expect(streakOf(container, 'b').state).toBe('unavailable');
    expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(2);
    expect(ring(container).getAttribute('value')).toBe('50');
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('watches the logged habit after a log and shows the new streak', async () => {
    const watched = deferred<Streak>();
    watchStreak.mockImplementation(() => watched.promise);
    stubDashboard([habit({ id: 'a' }), habit({ id: 'b' })], [], [
      [method('GET', '/api/tracking/streaks'), () => pageOf([streak('a', 2, 4)], 1, 1, 100)],
      [PUT_A, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), 201)],
    ]);
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);

    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    const [habitId, previous, day, options] = watchStreak.mock.calls[0]!;
    expect([habitId, previous, day]).toEqual(['a', streak('a', 2, 4), today]);
    expect((options as { signal: AbortSignal }).signal.aborted).toBe(false);

    watched.resolve(streak('a', 3, 4));
    await waitFor(() => expect(streakOf(container, 'a').current).toBe('3'));
    expect(streakOf(container, 'b').current).toBe('0');
  });

  it('starts the watch from zeros for a habit that had no streak', async () => {
    stubDashboard([habit({ id: 'a' })], [], [[PUT_A, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), 201)]]);
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await fireEvent.click(screen.getByRole('button', { name: 'Done' }));

    await waitFor(() => expect(watchStreak).toHaveBeenCalledWith('a', streak('a', 0, 0), today, expect.anything()));
  });

  it('aborts the previous watch on a new log of the same habit, and every watch on leaving the page', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    let status = 'done';
    stubDashboard([habit({ id: 'a' })], [], [[PUT_A, () => json(entry({ habitId: 'a', activityDate: today, status }), 201)]]);
    const { container, unmount } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await fireEvent.click(screen.getByRole('button', { name: 'Done' }));
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    status = 'missed';
    await fireEvent.click(screen.getByRole('button', { name: 'Missed' }));
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const signal = (n: number) => (watchStreak.mock.calls[n]![3] as { signal: AbortSignal }).signal;
    expect(signal(0).aborted).toBe(true);
    expect(signal(1).aborted).toBe(false);

    unmount();
    expect(signal(1).aborted).toBe(true);
  });

  it('follows every reading when a log replaces a watch that had not finished, so an intermediate value is not kept', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    let status = 'done';
    stubDashboard([habit({ id: 'a' })], [], [
      [method('GET', '/api/tracking/streaks'), () => pageOf([streak('a', 2, 2)], 1, 1, 100)],
      [PUT_A, () => json(entry({ habitId: 'a', activityDate: today, status }), 201)],
    ]);
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await fireEvent.click(screen.getByRole('button', { name: 'Done' }));
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    status = 'missed';
    await fireEvent.click(screen.getByRole('button', { name: 'Missed' }));
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const options = (n: number) => watchStreak.mock.calls[n]![3] as { follow?: (s: Streak) => void };
    expect(options(0).follow).toBeUndefined();
    const follow = options(1).follow!;
    follow(streak('a', 3, 3));
    await waitFor(() => expect(streakOf(container, 'a').current).toBe('3'));
    follow(streak('a', 0, 2));
    await waitFor(() => expect(streakOf(container, 'a')).toMatchObject({ current: '0', longest: '2' }));
  });

  it('watches a habit logged while the streaks were loading, once they arrive', async () => {
    const gate = deferred<Response>();
    stubDashboard([habit({ id: 'a' })], [], [
      [method('GET', '/api/tracking/streaks'), () => gate.promise as unknown as Response],
      [PUT_A, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), 201)],
    ]);
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('loading'));

    await fireEvent.click(screen.getByRole('button', { name: 'Done' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Done' }).getAttribute('aria-pressed')).toBe('true'));
    expect(watchStreak).not.toHaveBeenCalled();

    gate.resolve(pageOf([streak('a', 2, 2)], 1, 1, 100));
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    const [habitId, previous, , options] = watchStreak.mock.calls[0]!;
    expect([habitId, previous]).toEqual(['a', streak('a', 2, 2)]);
    expect(typeof (options as { follow?: unknown }).follow).toBe('function');
  });

  it('does not watch while the streaks are unavailable', async () => {
    stubDashboard([habit({ id: 'a' })], [], [
      [method('GET', '/api/tracking/streaks'), () => problem(503)],
      [PUT_A, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), 201)],
    ]);
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('unavailable'));

    await fireEvent.click(screen.getByRole('button', { name: 'Done' }));

    await waitFor(() => expect(screen.getByRole('button', { name: 'Done' }).getAttribute('aria-pressed')).toBe('true'));
    expect(watchStreak).not.toHaveBeenCalled();
  });
});
