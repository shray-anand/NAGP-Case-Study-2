// The challenge page: details, joining, the no-habit hint, own progress and the leaderboard
// (specs/005-challenges-leaderboards-badges US2, US3, contracts/web-routes.md, data-model.md section 18),
// with axe checks before and after joining and of the not-found page.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Progress } from '#lib/api/types.ts';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/challenges/c-1'), params: { challengeId: 'c-1' } as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));
const { watchProgress } = vi.hoisted(() => ({ watchProgress: vi.fn() }));
// A watchProgress the tests control (its timing is covered by challenges.test.ts).
vi.mock('#lib/challenges/watch.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('#lib/challenges/watch.ts')>()),
  watchProgress,
}));

import ChallengePage from '../routes/(app)/challenges/[challengeId]/+page.svelte';
import NewHabitPage from '../routes/(app)/habits/new/+page.svelte';
import { localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { deferred, habit, json, method, pageOf, problem, sessionResponse, stubRoutes, type Route } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { FULL_PAGE_SIZE, OK_STATUS, SETTLE_MS } from './constants.ts';

const today = localToday();

// Stand-ins for the library elements, so the page's property bindings (rows) can be read. Svelte sets a
// property only when the element's prototype has a setter for it, as Stencil's elements do.
beforeAll(() => {
  customElements.define(
    'tp-leaderboard',
    class extends HTMLElement {
      #rows: unknown[] = [];
      get rows() {
        return this.#rows;
      }
      set rows(value: unknown[]) {
        this.#rows = value;
      }
    },
  );
  customElements.define('tp-progress-card', class extends HTMLElement {});
});

function challenge(overrides: Record<string, unknown> = {}) {
  return {
    id: 'c-1',
    name: 'January Move',
    description: 'Move every day.',
    activityType: 'exercise',
    startDate: '2026-12-01',
    endDate: '2026-12-30',
    target: 2,
    status: 'active',
    lastDayToJoin: '2026-12-29',
    joined: false,
    canJoin: true,
    ...overrides,
  };
}

const progress = (figures: Pick<Progress, 'countedDays' | 'percentComplete'>): Progress => ({
  challengeId: 'c-1',
  ...figures,
});

const standings = {
  challengeId: 'c-1',
  results: 'live',
  finalOn: '2027-01-09',
  teams: [
    { teamId: 'team-1', ranked: true, rank: 1, percentComplete: 16, score: 1, participants: 3 },
    { teamId: 'team-2', ranked: false, rank: null, percentComplete: null, score: null, participants: null },
  ],
};

const teamsRoute: Route = [
  '/api/identity/teams',
  () =>
    json({
      items: [
        { id: 'team-1', name: 'Platform Engineering' },
        { id: 'team-2', name: 'Finance' },
      ],
      page: 1,
      pageSize: FULL_PAGE_SIZE,
      total: 2,
    }),
];
const habitsRoute = (items: unknown[] = [habit({ activityType: 'exercise' })]): Route => [
  '/api/habits',
  () => pageOf(items, items.length, 1, FULL_PAGE_SIZE),
];

/** Every request of the page, with `extra` matched first. */
function stubPage(extra: Route[] = [], body = challenge()) {
  return stubRoutes(
    ...extra,
    [method('GET', '/api/challenges/c-1?'), () => json(body)],
    [method('GET', '/api/challenges/c-1/leaderboard'), () => json(standings)],
    [method('GET', '/api/challenges/c-1/progress'), () => json(progress({ countedDays: 0, percentComplete: 0 }))],
    teamsRoute,
    habitsRoute(),
  );
}

const card = (container: HTMLElement) => container.querySelector('tp-progress-card');
const board = (container: HTMLElement) =>
  container.querySelector('tp-leaderboard') as (HTMLElement & { rows: Array<Record<string, unknown>> }) | null;
const urls = (fetch: ReturnType<typeof stubRoutes>, prefix: string) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith(prefix));

describe('challenge page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ team_id: 'team-1' }));
    watchProgress.mockReset();
    watchProgress.mockImplementation(async (_id: string, previous: Progress) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the details and the last day to join for today', async () => {
    const fetch = stubPage();

    const { container } = render(ChallengePage);

    await waitFor(() => expect(screen.getByRole('heading', { name: 'January Move' })).toBeTruthy());
    expect(await screen.findByText('Move every day.')).toBeTruthy();
    const details = screen.getByText('Last day to join').closest('dl')!;
    expect(details.textContent).toContain('2026-12-29');
    expect(details.textContent).toContain('Exercise');
    expect(details.textContent).toContain('2 days marked as done');
    expect(urls(fetch, '/api/challenges/c-1?')).toEqual([`/api/challenges/c-1?today=${today}`]);
    await expectNoSeriousViolations(container);
  });

  it('joins on 201 and shows "You\'re taking part", then watches the progress', async () => {
    const fetch = stubPage([
      [
        method('PUT', '/api/challenges/c-1/enrollment'),
        () => json({ challengeId: 'c-1', joinedOn: today }, HTTP_STATUS.created),
      ],
    ]);
    const { container } = render(ChallengePage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Join challenge' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));

    await waitFor(() => expect(screen.getByText("You're taking part")).toBeTruthy());
    expect(screen.queryByRole('button', { name: 'Join challenge' })).toBeNull();
    await expectNoSeriousViolations(container);
    expect(urls(fetch, '/api/challenges/c-1/enrollment')).toEqual([`/api/challenges/c-1/enrollment?today=${today}`]);
    await waitFor(() =>
      expect(watchProgress).toHaveBeenCalledWith(
        'c-1',
        progress({ countedDays: 0, percentComplete: 0 }),
        expect.anything(),
      ),
    );
  });

  it('treats an earlier join (200) the same way', async () => {
    stubPage([
      [method('PUT', '/api/challenges/c-1/enrollment'), () => json({ challengeId: 'c-1', joinedOn: today }, OK_STATUS)],
    ]);
    render(ChallengePage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Join challenge' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));

    await waitFor(() => expect(screen.getByText("You're taking part")).toBeTruthy());
  });

  it('disables the button while a join is in flight', async () => {
    const gate = deferred<Response>();
    stubPage([[method('PUT', '/api/challenges/c-1/enrollment'), () => gate.promise as unknown as Response]]);
    render(ChallengePage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Join challenge' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));

    const button = await waitFor(() => screen.getByRole('button', { name: 'Joining…' }) as HTMLButtonElement);
    expect(button.disabled).toBe(true);
    gate.resolve(json({ challengeId: 'c-1', joinedOn: today }, HTTP_STATUS.created));
    await waitFor(() => expect(screen.getByText("You're taking part")).toBeTruthy());
  });

  it("shows the problem's detail and no button when joining has closed (409)", async () => {
    stubPage([
      [
        method('PUT', '/api/challenges/c-1/enrollment'),
        () => problem(HTTP_STATUS.conflict, { detail: 'The target can no longer be reached in the days left.' }),
      ],
    ]);
    render(ChallengePage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Join challenge' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));

    await waitFor(() => expect(screen.getByText('The target can no longer be reached in the days left.')).toBeTruthy());
    expect(screen.queryByRole('button', { name: 'Join challenge' })).toBeNull();
  });

  it('shows not found when the challenge was deleted before the join (404)', async () => {
    stubPage([[method('PUT', '/api/challenges/c-1/enrollment'), () => problem(HTTP_STATUS.notFound)]]);
    render(ChallengePage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Join challenge' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Challenge not found' })).toBeTruthy());
  });

  it('shows not found for an unknown challenge', async () => {
    stubPage([[method('GET', '/api/challenges/c-1?'), () => problem(HTTP_STATUS.notFound)]]);

    const { container } = render(ChallengePage);

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Challenge not found' })).toBeTruthy());
    expect((await screen.findByRole('link', { name: 'See all challenges' })).getAttribute('href')).toBe('/challenges');
    await expectNoSeriousViolations(container);
  });

  it('says joining has closed when it can no longer be joined', async () => {
    stubPage([], challenge({ canJoin: false, status: 'ended' }));

    render(ChallengePage);

    await waitFor(() => expect(screen.getByText('The target can no longer be reached in the days left.')).toBeTruthy());
    expect(screen.queryByRole('button', { name: 'Join challenge' })).toBeNull();
  });

  it('links to a new habit of the type when the member has no active habit of it', async () => {
    stubPage([habitsRoute([habit({ activityType: 'hydration' })])]);

    render(ChallengePage);

    await waitFor(() => expect(screen.getByText(/No habit of yours counts toward this yet/)).toBeTruthy());
    expect(screen.getByRole('link', { name: 'Create an exercise habit' }).getAttribute('href')).toBe(
      '/habits/new?activityType=exercise',
    );
  });

  it('gives no hint when the member has an active habit of the type', async () => {
    stubPage();
    render(ChallengePage);
    await waitFor(() => expect(board(document.body)?.getAttribute('state')).toBe('ready'));

    expect(screen.queryByText(/No habit of yours counts toward this yet/)).toBeNull();
  });

  it('preselects the activity type on the new-habit page', async () => {
    page.url = new URL('http://localhost/habits/new?activityType=exercise');
    try {
      render(NewHabitPage);
      expect(((await screen.findByLabelText(/^Activity type/)) as HTMLSelectElement).value).toBe('exercise');
    } finally {
      page.url = new URL('http://localhost/challenges/c-1');
    }
  });
});

describe('challenge page progress and leaderboard', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ team_id: 'team-1' }));
    watchProgress.mockReset();
    watchProgress.mockImplementation(async (_id: string, previous: Progress) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it("shows the leaderboard with team names and the own team marked, for a member who hasn't joined", async () => {
    const fetch = stubPage();
    const { container } = render(ChallengePage);

    await waitFor(() => expect(board(container)?.getAttribute('state')).toBe('ready'));
    expect(board(container)!.rows).toEqual([
      {
        teamId: 'team-1',
        teamName: 'Platform Engineering',
        ranked: true,
        rank: 1,
        percentComplete: 16,
        score: 1,
        participants: 3,
      },
      {
        teamId: 'team-2',
        teamName: 'Finance',
        ranked: false,
        rank: null,
        percentComplete: null,
        score: null,
        participants: null,
      },
    ]);
    expect(board(container)!.getAttribute('own-team-id')).toBe('team-1');
    expect(board(container)!.getAttribute('results')).toBe('live');
    expect(card(container)).toBeNull();
    expect(urls(fetch, '/api/challenges/c-1/progress')).toEqual([]);
    expect(urls(fetch, '/api/challenges/c-1/leaderboard')).toEqual([`/api/challenges/c-1/leaderboard?today=${today}`]);
  });

  it("shows the joined member's own progress card", async () => {
    stubPage(
      [[method('GET', '/api/challenges/c-1/progress'), () => json(progress({ countedDays: 1, percentComplete: 50 }))]],
      challenge({ joined: true, canJoin: false }),
    );
    const { container } = render(ChallengePage);

    await waitFor(() => expect(card(container)?.getAttribute('state')).toBe('ready'));
    expect(card(container)!.getAttribute('value')).toBe('50');
    expect(card(container)!.getAttribute('value-text')).toBe('1 of 2 days');
    expect(card(container)!.getAttribute('detail')).toBe('1 day to go');
    expect(screen.getByText("You're taking part")).toBeTruthy();
  });

  it('marks only the progress unavailable on a 503; the leaderboard still shows', async () => {
    stubPage(
      [[method('GET', '/api/challenges/c-1/progress'), () => problem(HTTP_STATUS.unavailable)]],
      challenge({ joined: true, canJoin: false }),
    );
    const { container } = render(ChallengePage);

    await waitFor(() => expect(card(container)?.getAttribute('state')).toBe('unavailable'));
    await waitFor(() => expect(board(container)?.getAttribute('state')).toBe('ready'));
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('marks only the leaderboard unavailable on a 503; the progress and the page still show', async () => {
    stubPage(
      [
        [method('GET', '/api/challenges/c-1/leaderboard'), () => problem(HTTP_STATUS.unavailable)],
        [method('GET', '/api/challenges/c-1/progress'), () => json(progress({ countedDays: 1, percentComplete: 50 }))],
      ],
      challenge({ joined: true, canJoin: false }),
    );
    const { container } = render(ChallengePage);

    await waitFor(() => expect(board(container)?.getAttribute('state')).toBe('unavailable'));
    await waitFor(() => expect(card(container)?.getAttribute('state')).toBe('ready'));
    expect(screen.getByRole('heading', { name: 'January Move' })).toBeTruthy();
  });

  it('shows "Unknown team" when the team list can\'t be read', async () => {
    stubPage([['/api/identity/teams', () => problem(HTTP_STATUS.unavailable)]]);
    const { container } = render(ChallengePage);

    await waitFor(() => expect(board(container)?.getAttribute('state')).toBe('ready'));
    expect(board(container)!.rows.map((row) => row.teamName)).toEqual(['Unknown team', 'Unknown team']);
  });

  it('after a join, shows the changed progress and re-reads the leaderboard once', async () => {
    const watched = deferred<Progress>();
    watchProgress.mockImplementation(() => watched.promise);
    const fetch = stubPage([
      [
        method('PUT', '/api/challenges/c-1/enrollment'),
        () => json({ challengeId: 'c-1', joinedOn: today }, HTTP_STATUS.created),
      ],
    ]);
    const { container } = render(ChallengePage);
    await waitFor(() => expect(board(container)?.getAttribute('state')).toBe('ready'));

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));
    await waitFor(() => expect(watchProgress).toHaveBeenCalledTimes(1));
    expect(urls(fetch, '/api/challenges/c-1/leaderboard').length).toBe(1);

    watched.resolve(progress({ countedDays: 1, percentComplete: 50 }));
    await waitFor(() => expect(card(container)?.getAttribute('value-text')).toBe('1 of 2 days'));
    await waitFor(() => expect(urls(fetch, '/api/challenges/c-1/leaderboard').length).toBe(2));
  });

  it('does not re-read the leaderboard when the watch sees no change', async () => {
    const fetch = stubPage([
      [
        method('PUT', '/api/challenges/c-1/enrollment'),
        () => json({ challengeId: 'c-1', joinedOn: today }, HTTP_STATUS.created),
      ],
    ]);
    const { container } = render(ChallengePage);
    await waitFor(() => expect(board(container)?.getAttribute('state')).toBe('ready'));

    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));
    await waitFor(() => expect(watchProgress).toHaveBeenCalledTimes(1));
    await new Promise((resolve) => setTimeout(resolve, SETTLE_MS));

    expect(urls(fetch, '/api/challenges/c-1/leaderboard').length).toBe(1);
  });

  it('aborts the watch on leaving the page', async () => {
    watchProgress.mockImplementation(() => new Promise(() => {}));
    stubPage([
      [
        method('PUT', '/api/challenges/c-1/enrollment'),
        () => json({ challengeId: 'c-1', joinedOn: today }, HTTP_STATUS.created),
      ],
    ]);
    const { unmount } = render(ChallengePage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Join challenge' })).toBeTruthy());
    await fireEvent.click(screen.getByRole('button', { name: 'Join challenge' }));
    await waitFor(() => expect(watchProgress).toHaveBeenCalledTimes(1));

    const signal = (watchProgress.mock.calls[0]![2] as { signal: AbortSignal }).signal;
    expect(signal.aborted).toBe(false);
    unmount();
    expect(signal.aborted).toBe(true);
  });
});
