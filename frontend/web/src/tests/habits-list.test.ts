// The habit list: URL-driven filters, the debounced search and the cards (specs/003 contracts/web-routes.md, FR-030),
// and the streaks in each card (specs/004 contracts/web-routes.md, FR-023 to FR-025).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import HabitsPage from '../routes/(app)/habits/+page.svelte';
import { session } from '#lib/session/session.svelte.ts';
import { localToday } from '#lib/core/dates.ts';
import { entry, habit, json, method, pageOf, problem, sessionResponse, stubRoutes, type Route } from './support';
import { expectNoSeriousViolations } from './a11y.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { FULL_PAGE_SIZE } from './constants.ts';

/** The habit-list requests only, leaving out the streak read. */
const listUrls = (fetch: ReturnType<typeof stubRoutes>) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/habits'));
const lastListUrl = (fetch: ReturnType<typeof stubRoutes>) => listUrls(fetch).at(-1)!;
const streakUrls = (fetch: ReturnType<typeof stubRoutes>) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/tracking/streaks'));

const noStreaks: Route = [method('GET', '/api/tracking/streaks'), () => pageOf([], 0, 1, FULL_PAGE_SIZE)];

/** The tp-streak in the card of the habit linked as /habits/{id}. */
function streakOf(container: HTMLElement, id: string) {
  const el = container.querySelector(`tp-habit-card[href="/habits/${id}"] > tp-streak`)!;
  return {
    slot: el.getAttribute('slot'),
    state: el.getAttribute('state'),
    current: el.getAttribute('current'),
    longest: el.getAttribute('longest'),
  };
}

describe('habit list page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    page.url = new URL('http://localhost/habits');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('restores every filter from the URL and sends it to the API', async () => {
    page.url = new URL('http://localhost/habits?q=walk&type=exercise&status=active&status=archived&page=2');
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)], noStreaks);

    render(HabitsPage);

    await waitFor(() => expect(listUrls(fetch).length).toBe(1));
    expect(lastListUrl(fetch)).toBe(
      '/api/habits?q=walk&activityType=exercise&status=active&status=archived&page=2&pageSize=20',
    );
    expect((screen.getByLabelText('Search') as HTMLInputElement).value).toBe('walk');
    expect((screen.getByLabelText('Activity type') as HTMLSelectElement).value).toBe('exercise');
    expect((screen.getByLabelText('Archived') as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText('Completed') as HTMLInputElement).checked).toBe(false);
    expect(goto).not.toHaveBeenCalled();
  });

  it('writes a type change to the URL without a history entry and reloads', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)], noStreaks);
    render(HabitsPage);
    await waitFor(() => expect(listUrls(fetch).length).toBe(1));

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/habits?type=sleep', { replace: true, reset: false }));
    await waitFor(() => expect(lastListUrl(fetch)).toContain('activityType=sleep'));
  });

  it('debounces the search by 250 ms', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)], noStreaks);
    render(HabitsPage);
    await waitFor(() => expect(listUrls(fetch).length).toBe(1));

    await fireEvent.input(screen.getByLabelText('Search'), { target: { value: 'w' } });
    await fireEvent.input(screen.getByLabelText('Search'), { target: { value: 'walk' } });
    expect(goto).not.toHaveBeenCalled();

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/habits?q=walk', { replace: true, reset: false }));
    expect(goto).toHaveBeenCalledTimes(1);
  });

  it('repeats status in the URL when the archived box is ticked', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)], noStreaks);
    render(HabitsPage);
    await waitFor(() => expect(listUrls(fetch).length).toBe(1));

    await fireEvent.click(screen.getByLabelText('Archived'));

    await waitFor(() =>
      expect(goto).toHaveBeenCalledWith('/habits?status=active&status=completed&status=archived', {
        replace: true,
        reset: false,
      }),
    );
  });

  it('shows each habit as a card that links to it', async () => {
    stubRoutes(
      [
        '/api/habits',
        () =>
          pageOf([habit({ id: 'h-1', name: 'Lunchtime walk', activityType: 'exercise', visibility: 'team-shared' })]),
      ],
      noStreaks,
    );

    const { container } = render(HabitsPage);

    await waitFor(() => expect(container.querySelector('tp-habit-card')).not.toBeNull());
    const card = container.querySelector('tp-habit-card')!;
    expect(card.getAttribute('href')).toBe('/habits/h-1');
    expect(card.getAttribute('activity-type')).toBe('Exercise');
  });

  it('invites a member with no habits to create one', async () => {
    stubRoutes(['/api/habits', () => pageOf([], 0)], noStreaks);

    render(HabitsPage);

    await waitFor(() => expect(screen.getByText(/You have no habits yet/)).toBeTruthy());
    expect((await screen.findByRole('link', { name: 'Create your first habit' })).getAttribute('href')).toBe(
      '/habits/new',
    );
  });

  it('shows each card streak from one read for today, with zeros for a habit that has none, in every status', async () => {
    const fetch = stubRoutes(
      [
        '/api/habits',
        () =>
          pageOf([habit({ id: 'a' }), habit({ id: 'b', status: 'archived' }), habit({ id: 'c', status: 'completed' })]),
      ],
      [
        method('GET', '/api/tracking/streaks'),
        () =>
          pageOf(
            [
              { habitId: 'a', currentStreak: 4, longestStreak: 9 },
              { habitId: 'b', currentStreak: 0, longestStreak: 2 },
            ],
            2,
            1,
            FULL_PAGE_SIZE,
          ),
      ],
    );

    const { container } = render(HabitsPage);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));
    expect(streakOf(container, 'a')).toEqual({ slot: 'streak', state: 'ready', current: '4', longest: '9' });
    expect(streakOf(container, 'b')).toEqual({ slot: 'streak', state: 'ready', current: '0', longest: '2' });
    expect(streakOf(container, 'c')).toEqual({ slot: 'streak', state: 'ready', current: '0', longest: '0' });
    expect(streakUrls(fetch)).toEqual([`/api/tracking/streaks?today=${localToday()}&page=1&pageSize=100`]);
  });

  it('marks only the streaks unavailable on a 503, while the cards and filters still work (FR-025)', async () => {
    const fetch = stubRoutes(
      ['/api/habits', () => pageOf([habit({ id: 'a' })])],
      [method('GET', '/api/tracking/streaks'), () => problem(HTTP_STATUS.unavailable)],
    );

    const { container } = render(HabitsPage);

    await waitFor(() => expect(streakOf(container, 'a').state).toBe('unavailable'));
    expect(screen.queryByRole('alert')).toBeNull();
    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });
    await waitFor(() => expect(lastListUrl(fetch)).toContain('activityType=sleep'));
  });

  it('reads the streaks once per visit, not on each filter change', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([habit({ id: 'a' })])], noStreaks);
    const { container } = render(HabitsPage);
    await waitFor(() => expect(streakOf(container, 'a').state).toBe('ready'));

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });
    await waitFor(() => expect(listUrls(fetch).length).toBe(2));
    await fireEvent.click(screen.getByLabelText('Archived'));
    const readsAfterTwoChanges = 3;
    await waitFor(() => expect(listUrls(fetch).length).toBe(readsAfterTwoChanges));

    expect(streakUrls(fetch).length).toBe(1);
    expect(streakOf(container, 'a').state).toBe('ready');
  });

  it('logs a day from the ribbon, shows the stored status and starts no streak watch, as before', async () => {
    const today = localToday();
    const fetch = stubRoutes(
      ['/api/habits', () => pageOf([habit({ id: 'a' })])],
      noStreaks,
      [method('GET', '/api/tracking/entries'), () => pageOf([], 0, 1, FULL_PAGE_SIZE)],
      [
        method('PUT', '/api/tracking/habits/a/'),
        () => json(entry({ habitId: 'a', activityDate: today, status: 'done' }), HTTP_STATUS.created),
      ],
    );
    const { container } = render(HabitsPage);

    const done = await screen.findByRole('button', { name: 'Done' });
    await fireEvent.click(done);

    await waitFor(() => expect(screen.getByRole('button', { name: 'Done' }).getAttribute('aria-pressed')).toBe('true'));
    const urls = fetch.mock.calls.map(([url]) => String(url));
    expect(urls).toContain(`/api/tracking/habits/a/entries/${today}`);
    expect(urls.filter((url) => url.includes('/streak'))).toEqual([
      `/api/tracking/streaks?today=${today}&page=1&pageSize=100`,
    ]);
    await expectNoSeriousViolations(container);
  });
});
