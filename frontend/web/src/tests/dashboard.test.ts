// The dashboard: the "Your account" card (US5, FR-026), "Today" with the progress ring
// (specs/003 FR-029, data-model.md section 9), the streaks (specs/004 FR-023 to FR-025,
// data-model.md section 11) and the challenges (specs/005 FR-027, FR-029, data-model.md section 18).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Progress, Streak } from '#lib/api/types.ts';

const { watchStreak, watchProgress } = vi.hoisted(() => ({ watchStreak: vi.fn(), watchProgress: vi.fn() }));
vi.mock('$app/navigation', () => ({ goto: vi.fn() }));
// The real loadStreaks, and a watchStreak the tests control (its timing is covered by streaks.test.ts).
vi.mock('#lib/streaks/watch.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('#lib/streaks/watch.ts')>()),
  watchStreak,
}));
// The same for watchProgress (its timing is covered by challenges.test.ts).
vi.mock('#lib/challenges/watch.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('#lib/challenges/watch.ts')>()),
  watchProgress,
}));

import Dashboard from '../routes/(app)/+page.svelte';
import { expectNoSeriousViolations } from './a11y.ts';
import { addDays, localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import {
  account,
  deferred,
  entry,
  habit,
  json,
  method,
  pageOf,
  problem,
  sessionResponse,
  stubRoutes,
  type Route,
} from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { FULL_PAGE_SIZE, LAST_7_DAYS_START, WATCH_OPTIONS_ARG } from './constants.ts';

const today = localToday();

function card(): Record<string, string> {
  const dl = screen.getByText('Display name').closest('dl')!;
  const terms = [...dl.querySelectorAll('dt')].map((d) => d.textContent ?? '');
  const values = [...dl.querySelectorAll('dd')].map((d) => d.textContent ?? '');
  return Object.fromEntries(terms.map((t, i) => [t, values[i]!]));
}

/**
 * The dashboard's requests: the account, the active habits, today's entries, the streaks and the
 * joined challenges (none by default). `extra` routes are matched first, so they can replace any.
 */
function stubDashboard(habits: unknown[], entries: unknown[], extra: Route[] = [], me = account()) {
  return stubRoutes(
    ...extra,
    ['/api/identity/me', () => json(me)],
    ['/api/habits', () => json({ items: habits, page: 1, pageSize: 100, total: habits.length })],
    [method('GET', '/api/tracking/entries'), () => pageOf(entries)],
    [method('GET', '/api/tracking/streaks'), () => pageOf([], 0, 1, FULL_PAGE_SIZE)],
    [method('GET', '/api/challenges?'), () => pageOf([], 0, 1, FULL_PAGE_SIZE)],
    [
      '/api/identity/teams',
      () => json({ items: [{ id: 'team-1', name: 'Platform Engineering' }], page: 1, pageSize: 100, total: 1 }),
    ],
  );
}

/** Clicks the `index`-th button named `name` once the ribbon has rendered it enabled. */
async function press(name: string, index = 0) {
  const button = await waitFor(() => {
    const found = screen.getAllByRole('button', { name })[index] as HTMLButtonElement;
    expect(found.disabled).toBe(false);
    return found;
  });
  await fireEvent.click(button);
}

const ring = (container: HTMLElement) => container.querySelector('tp-progress-ring')!;

const streak = (habitId: string, figures: Pick<Streak, 'currentStreak' | 'longestStreak'>): Streak => ({
  habitId,
  ...figures,
});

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

const putA = method('PUT', '/api/tracking/habits/a/');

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

  it('asks only for active habits and for the ribbon week', async () => {
    session.signIn(sessionResponse());
    const fetch = stubDashboard([], []);

    render(Dashboard);

    const startupReads = 3;
    await waitFor(() => expect(fetch.mock.calls.length).toBeGreaterThanOrEqual(startupReads));
    const urls = fetch.mock.calls.map(([url]) => String(url));
    expect(urls).toContain('/api/habits?status=active&page=1&pageSize=100');
    expect(urls).toContain(
      `/api/tracking/entries?from=${addDays(today, LAST_7_DAYS_START)}&to=${today}&page=1&pageSize=100`,
    );
  });

  it('shows 0% and a link to create a habit when there are no habits', async () => {
    session.signIn(sessionResponse());
    stubDashboard([], []);

    const { container } = render(Dashboard);

    await waitFor(() =>
      expect(screen.getByRole('link', { name: 'Create your first habit' }).getAttribute('href')).toBe('/habits/new'),
    );
    expect(ring(container).getAttribute('value')).toBe('0');
  });

  it('counts one done habit out of one as 100%', async () => {
    session.signIn(sessionResponse());
    stubDashboard([habit({ id: 'a' })], [entry({ habitId: 'a', activityDate: today, status: 'done' })]);

    const { container } = render(Dashboard);

    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('100'));
    expect(await screen.findByText('1 of 1 logged today')).toBeTruthy();
    await expectNoSeriousViolations(container);
  });

  it('counts done habits out of several, ignoring missed ones', async () => {
    session.signIn(sessionResponse());
    stubDashboard(
      [habit({ id: 'a' }), habit({ id: 'b' }), habit({ id: 'c' })],
      [
        entry({ id: 'e1', habitId: 'a', activityDate: today, status: 'done' }),
        entry({ id: 'e2', habitId: 'b', activityDate: today, status: 'missed' }),
      ],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('33'));
  });

  it('ignores a done entry today whose habit is no longer active, so the ring stays at or below 100%', async () => {
    session.signIn(sessionResponse());
    stubDashboard(
      [habit({ id: 'a' })],
      [
        entry({ id: 'e1', habitId: 'a', activityDate: today, status: 'done' }),
        entry({ id: 'e2', habitId: 'completed-today', activityDate: today, status: 'done' }),
      ],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(ring(container).getAttribute('value')).toBe('100'));
    expect(await screen.findByText('1 of 1 logged today')).toBeTruthy();
  });

  it('updates the ring after Done and offers Retry after a 503', async () => {
    session.signIn(sessionResponse());
    let attempts = 0;
    stubDashboard(
      [habit({ id: 'a' }), habit({ id: 'b' })],
      [],
      [
        [
          method('PUT', '/api/tracking/habits/'),
          () =>
            ++attempts === 1
              ? problem(HTTP_STATUS.unavailable)
              : json(entry({ habitId: 'a', activityDate: today, status: 'done' }), HTTP_STATUS.created),
        ],
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(2));

    await press('Done');
    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain("Couldn't save. Try again."));
    expect(ring(container).getAttribute('value')).toBe('0');

    await press('Retry');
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
    const fetch = stubDashboard(
      [habit({ id: 'a' }), habit({ id: 'b' })],
      [],
      [
        [
          method('GET', '/api/tracking/streaks'),
          () => pageOf([streak('a', { currentStreak: 3, longestStreak: 5 })], 1, 1, FULL_PAGE_SIZE),
        ],
      ],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));
    expect(streakOf(container, 'a')).toEqual({ slot: 'streak', state: 'ready', current: '3', longest: '5' });
    expect(streakOf(container, 'b')).toEqual({ slot: 'streak', state: 'ready', current: '0', longest: '0' });
    const streakCalls = fetch.mock.calls
      .map(([url]) => String(url))
      .filter((url) => url.startsWith('/api/tracking/streaks'));
    expect(streakCalls).toEqual([`/api/tracking/streaks?today=${today}&page=1&pageSize=100`]);
  });

  it('shows loading until the streaks arrive', async () => {
    const gate = deferred<Response>();
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [[method('GET', '/api/tracking/streaks'), () => gate.promise as unknown as Response]],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('loading'));
    gate.resolve(pageOf([streak('a', { currentStreak: 1, longestStreak: 1 })], 1, 1, FULL_PAGE_SIZE));
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));
    expect(streakOf(container, 'a').current).toBe('1');
  });

  it('marks only the streaks unavailable on a 503, while the habits, ring and controls still work (FR-025)', async () => {
    stubDashboard(
      [habit({ id: 'a' }), habit({ id: 'b' })],
      [entry({ habitId: 'a', activityDate: today, status: 'done' })],
      [[method('GET', '/api/tracking/streaks'), () => problem(HTTP_STATUS.unavailable)]],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('unavailable'));
    expect(streakOf(container, 'b').state).toBe('unavailable');
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(2));
    expect(ring(container).getAttribute('value')).toBe('50');
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('watches the logged habit after a log and shows the new streak', async () => {
    const watched = deferred<Streak>();
    watchStreak.mockImplementation(() => watched.promise);
    stubDashboard(
      [habit({ id: 'a' }), habit({ id: 'b' })],
      [],
      [
        [
          method('GET', '/api/tracking/streaks'),
          () => pageOf([streak('a', { currentStreak: 2, longestStreak: 4 })], 1, 1, FULL_PAGE_SIZE),
        ],
        [putA, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), HTTP_STATUS.created)],
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await press('Done');

    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    const [habitId, previous, day, options] = watchStreak.mock.calls[0]!;
    expect([habitId, previous, day]).toEqual(['a', streak('a', { currentStreak: 2, longestStreak: 4 }), today]);
    expect((options as { signal: AbortSignal }).signal.aborted).toBe(false);

    watched.resolve(streak('a', { currentStreak: 3, longestStreak: 4 }));
    await waitFor(() => expect(streakOf(container, 'a').current).toBe('3'));
    expect(streakOf(container, 'b').current).toBe('0');
  });

  it('starts the watch from zeros for a habit that had no streak', async () => {
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [[putA, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), HTTP_STATUS.created)]],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await press('Done');

    await waitFor(() =>
      expect(watchStreak).toHaveBeenCalledWith(
        'a',
        streak('a', { currentStreak: 0, longestStreak: 0 }),
        today,
        expect.anything(),
      ),
    );
  });

  it('aborts the previous watch on a new log of the same habit, and every watch on leaving the page', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    let status = 'done';
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [[putA, () => json(entry({ habitId: 'a', activityDate: today, status }), HTTP_STATUS.created)]],
    );
    const { container, unmount } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await press('Done');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    status = 'missed';
    await press('Missed');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const signal = (n: number) => (watchStreak.mock.calls[n]![WATCH_OPTIONS_ARG] as { signal: AbortSignal }).signal;
    expect(signal(0).aborted).toBe(true);
    expect(signal(1).aborted).toBe(false);

    unmount();
    expect(signal(1).aborted).toBe(true);
  });

  it('follows every reading when a log replaces a watch that had not finished, so an intermediate value is not kept', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    let status = 'done';
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [
        [
          method('GET', '/api/tracking/streaks'),
          () => pageOf([streak('a', { currentStreak: 2, longestStreak: 2 })], 1, 1, FULL_PAGE_SIZE),
        ],
        [putA, () => json(entry({ habitId: 'a', activityDate: today, status }), HTTP_STATUS.created)],
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await press('Done');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    status = 'missed';
    await press('Missed');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const options = (n: number) => watchStreak.mock.calls[n]![WATCH_OPTIONS_ARG] as { follow?: (s: Streak) => void };
    expect(options(0).follow).toBeUndefined();
    const follow = options(1).follow!;
    follow(streak('a', { currentStreak: 3, longestStreak: 3 }));
    await waitFor(() => expect(streakOf(container, 'a').current).toBe('3'));
    follow(streak('a', { currentStreak: 0, longestStreak: 2 }));
    await waitFor(() => expect(streakOf(container, 'a')).toMatchObject({ current: '0', longest: '2' }));
  });

  it('watches a habit logged while the streaks were loading, once they arrive', async () => {
    const gate = deferred<Response>();
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [
        [method('GET', '/api/tracking/streaks'), () => gate.promise as unknown as Response],
        [putA, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), HTTP_STATUS.created)],
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('loading'));

    await press('Done');
    await waitFor(() => expect(screen.getByRole('button', { name: 'Done' }).getAttribute('aria-pressed')).toBe('true'));
    expect(watchStreak).not.toHaveBeenCalled();

    gate.resolve(pageOf([streak('a', { currentStreak: 2, longestStreak: 2 })], 1, 1, FULL_PAGE_SIZE));
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    const [habitId, previous, , options] = watchStreak.mock.calls[0]!;
    expect([habitId, previous]).toEqual(['a', streak('a', { currentStreak: 2, longestStreak: 2 })]);
    expect(typeof (options as { follow?: unknown }).follow).toBe('function');
  });

  it('does not watch while the streaks are unavailable', async () => {
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [
        [method('GET', '/api/tracking/streaks'), () => problem(HTTP_STATUS.unavailable)],
        [putA, () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), HTTP_STATUS.created)],
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('unavailable'));

    await press('Done');

    await waitFor(() => expect(screen.getByRole('button', { name: 'Done' }).getAttribute('aria-pressed')).toBe('true'));
    expect(watchStreak).not.toHaveBeenCalled();
  });
});

describe('dashboard challenges', () => {
  const progress = (challengeId: string, figures: Pick<Progress, 'countedDays' | 'percentComplete'>): Progress => ({
    challengeId,
    ...figures,
  });

  function challenge(overrides: Record<string, unknown> = {}) {
    return {
      id: 'c-1',
      name: 'January Move',
      description: null,
      activityType: 'hydration',
      startDate: today,
      endDate: today,
      target: 2,
      status: 'active',
      lastDayToJoin: today,
      joined: true,
      canJoin: false,
      ...overrides,
    };
  }

  const standings = (challengeId: string) =>
    json({
      challengeId,
      results: 'live',
      finalOn: today,
      teams: [
        { teamId: 'team-1', ranked: true, rank: 2, percentComplete: 16, score: 1, participants: 3 },
        { teamId: 'team-x', ranked: true, rank: 1, percentComplete: 50, score: 3, participants: 3 },
      ],
    });

  /** The joined challenges with their progress and leaderboard reads. */
  const challengeRoutes = (items: ReturnType<typeof challenge>[]): Route[] => [
    [method('GET', '/api/challenges?'), () => pageOf(items, items.length, 1, FULL_PAGE_SIZE)],
    ...items.flatMap((c): Route[] => [
      [
        method('GET', `/api/challenges/${c.id}/progress`),
        () => json(progress(c.id, { countedDays: 1, percentComplete: 50 })),
      ],
      [method('GET', `/api/challenges/${c.id}/leaderboard`), () => standings(c.id)],
    ]),
  ];

  const cardFor = (container: HTMLElement, id: string) =>
    container.querySelector(`tp-progress-card[href="/challenges/${id}"]`);
  const urls = (fetch: ReturnType<typeof stubRoutes>, prefix: string) =>
    fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith(prefix));

  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ team_id: 'team-1' }));
    watchStreak.mockReset();
    watchStreak.mockImplementation(async (_habitId: string, previous: Streak) => previous);
    watchProgress.mockReset();
    watchProgress.mockImplementation(async (_id: string, previous: Progress) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it("shows one card per active joined challenge, with own progress and the own team's standing", async () => {
    const fetch = stubDashboard(
      [],
      [],
      challengeRoutes([challenge(), challenge({ id: 'c-2', name: 'Sleep month', activityType: 'sleep', target: 1 })]),
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(cardFor(container, 'c-1')?.getAttribute('state')).toBe('ready'));
    const first = cardFor(container, 'c-1')!;
    expect(first.getAttribute('heading')).toBe('January Move');
    expect(first.getAttribute('value')).toBe('50');
    expect(first.getAttribute('value-text')).toBe('1 of 2 days');
    await waitFor(() => expect(first.getAttribute('detail')).toBe('Your team: rank 2 of 2, 16%'));
    expect(cardFor(container, 'c-2')?.getAttribute('value-text')).toBe('1 of 1 day');
    expect(urls(fetch, '/api/challenges?')).toEqual([
      `/api/challenges?today=${today}&status=active&pageSize=100&joined=true`,
    ]);
  });

  it('invites a member with no joined challenge to find one', async () => {
    stubDashboard([], []);

    render(Dashboard);

    await waitFor(() => expect(screen.getByText(/You haven't joined a challenge yet/)).toBeTruthy());
    expect((await screen.findByRole('link', { name: 'Find a challenge' })).getAttribute('href')).toBe('/challenges');
  });

  it('loads the challenges only after the habits and streaks', async () => {
    const gate = deferred<Response>();
    const fetch = stubDashboard(
      [habit({ id: 'a' })],
      [],
      [
        [method('GET', '/api/tracking/streaks'), () => gate.promise as unknown as Response],
        ...challengeRoutes([challenge()]),
      ],
    );

    const { container } = render(Dashboard);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('loading'));
    expect(await screen.findByText('Loading challenges…')).toBeTruthy();
    expect(urls(fetch, '/api/challenges')).toEqual([]);

    gate.resolve(pageOf([], 0, 1, FULL_PAGE_SIZE));
    await waitFor(() => expect(cardFor(container, 'c-1')).not.toBeNull());
  });

  it('marks only the section unavailable when the list fails; habits and streaks still work', async () => {
    stubDashboard(
      [habit({ id: 'a' })],
      [],
      [[method('GET', '/api/challenges?'), () => problem(HTTP_STATUS.unavailable)]],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(screen.getByText('Challenges temporarily unavailable')).toBeTruthy());
    expect(streakOf(container, 'a').state).toBe('ready');
    expect(await screen.findByRole('button', { name: 'Done' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('marks a card unavailable when its progress fails, and its standing line when the leaderboard fails', async () => {
    stubDashboard(
      [],
      [],
      [
        [method('GET', '/api/challenges/c-1/progress'), () => problem(HTTP_STATUS.unavailable)],
        [method('GET', '/api/challenges/c-1/leaderboard'), () => problem(HTTP_STATUS.unavailable)],
        ...challengeRoutes([challenge()]),
      ],
    );

    const { container } = render(Dashboard);

    await waitFor(() => expect(cardFor(container, 'c-1')?.getAttribute('state')).toBe('unavailable'));
    await waitFor(() =>
      expect(cardFor(container, 'c-1')?.getAttribute('detail')).toBe('Team standing temporarily unavailable'),
    );
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('watches a challenge after a log of its activity type only, then re-reads its leaderboard once', async () => {
    const watched = deferred<Progress>();
    watchProgress.mockImplementation(() => watched.promise);
    const fetch = stubDashboard(
      [habit({ id: 'a', activityType: 'hydration' })],
      [],
      [
        [
          putA,
          () =>
            json(
              entry({ habitId: 'a', activityType: 'hydration', activityDate: today, status: 'done' }),
              HTTP_STATUS.created,
            ),
        ],
        ...challengeRoutes([challenge(), challenge({ id: 'c-2', name: 'Sleep month', activityType: 'sleep' })]),
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(cardFor(container, 'c-2')?.getAttribute('state')).toBe('ready'));
    await waitFor(() => expect(urls(fetch, '/api/challenges/c-1/leaderboard').length).toBe(1));

    await press('Done');

    await waitFor(() => expect(watchProgress).toHaveBeenCalledTimes(1));
    const [challengeId, previous, options] = watchProgress.mock.calls[0]!;
    expect([challengeId, previous]).toEqual(['c-1', progress('c-1', { countedDays: 1, percentComplete: 50 })]);
    expect((options as { signal: AbortSignal }).signal.aborted).toBe(false);

    watched.resolve(progress('c-1', { countedDays: 2, percentComplete: 100 }));
    await waitFor(() => expect(cardFor(container, 'c-1')?.getAttribute('value-text')).toBe('2 of 2 days'));
    await waitFor(() => expect(urls(fetch, '/api/challenges/c-1/leaderboard').length).toBe(2));
    expect(urls(fetch, '/api/challenges/c-2/leaderboard').length).toBe(1);
  });

  it('does not watch after a log of another activity type', async () => {
    stubDashboard(
      [habit({ id: 'a', activityType: 'hydration' })],
      [],
      [
        [
          putA,
          () =>
            json(
              entry({ habitId: 'a', activityType: 'hydration', activityDate: today, status: 'done' }),
              HTTP_STATUS.created,
            ),
        ],
        ...challengeRoutes([challenge({ activityType: 'sleep' })]),
      ],
    );
    const { container } = render(Dashboard);
    await waitFor(() => expect(cardFor(container, 'c-1')?.getAttribute('state')).toBe('ready'));

    await press('Done');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));

    expect(watchProgress).not.toHaveBeenCalled();
  });

  it('aborts the challenge watches on leaving the page', async () => {
    watchProgress.mockImplementation(() => new Promise(() => {}));
    stubDashboard(
      [habit({ id: 'a', activityType: 'hydration' })],
      [],
      [
        [
          putA,
          () =>
            json(
              entry({ habitId: 'a', activityType: 'hydration', activityDate: today, status: 'done' }),
              HTTP_STATUS.created,
            ),
        ],
        ...challengeRoutes([challenge()]),
      ],
    );
    const { container, unmount } = render(Dashboard);
    await waitFor(() => expect(cardFor(container, 'c-1')?.getAttribute('state')).toBe('ready'));
    await press('Done');
    await waitFor(() => expect(watchProgress).toHaveBeenCalledTimes(1));

    const signal = (watchProgress.mock.calls[0]![2] as { signal: AbortSignal }).signal;
    unmount();
    expect(signal.aborted).toBe(true);
  });
});
