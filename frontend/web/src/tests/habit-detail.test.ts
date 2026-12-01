// The habit page: owner and teammate views, 404, the day strip, retry on 503, conflicts and completion
// (specs/003 contracts/web-routes.md, FR-015, FR-031), and the owner's streak (specs/004
// contracts/web-routes.md, FR-023 to FR-025).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Streak } from '#lib/api/client.ts';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits/habit-1'), params: { habitId: 'habit-1' } as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));
const { watchStreak } = vi.hoisted(() => ({ watchStreak: vi.fn() }));
// A watchStreak the tests control (its timing is covered by streaks.test.ts).
vi.mock('#lib/streaks.ts', async (importOriginal) => ({ ...(await importOriginal<typeof import('#lib/streaks.ts')>()), watchStreak }));

import HabitPage from '../routes/(app)/habits/[habitId]/+page.svelte';
import NewHabitPage from '../routes/(app)/habits/new/+page.svelte';
import { localToday } from '#lib/dates.ts';
import { session } from '#lib/session.svelte.ts';
import { deferred, entry, habit, json, method, pageOf, problem, sessionResponse, stubRoutes, type Route } from './support';

const today = localToday();

const streak = (currentStreak: number, longestStreak: number): Streak => ({ habitId: 'habit-1', currentStreak, longestStreak });

/** GET the owner's streak for habit-1, answered with `respond` (no streak by default). */
const streakRoute = (respond: () => Response = () => json(streak(0, 0))): Route => [method('GET', '/api/tracking/habits/habit-1/streak'), respond];
const STREAK = streakRoute();

/** The tp-streak near the heading: its state and its two values. */
function shownStreak(container: HTMLElement) {
  const el = container.querySelector('.title tp-streak');
  return el && { state: el.getAttribute('state'), current: el.getAttribute('current'), longest: el.getAttribute('longest') };
}

describe('habit page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    vi.stubGlobal('confirm', vi.fn(() => true));
    watchStreak.mockReset();
    watchStreak.mockImplementation(async (_habitId: string, previous: Streak) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the owner the edit form, the fixed activity type and 8 loggable days', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([entry({ activityDate: today, status: 'missed' })])],
      STREAK,
    );

    const { container } = render(HabitPage);

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Edit' })).toBeTruthy());
    expect(screen.getByText("Hydration (can't be changed)")).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Mark completed' })).toBeTruthy();
    await waitFor(() => expect(container.querySelectorAll('.day').length).toBe(8));
    expect(container.querySelector('.day tp-status-badge')!.getAttribute('status')).toBe('missed');
    expect(fetch.mock.calls.some(([url]) => String(url).startsWith('/api/tracking/entries?habitId=habit-1&from='))).toBe(true);
    expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8);
  });

  it('shows a teammate a read-only view with no controls', async () => {
    const fetch = stubRoutes([method('GET', '/api/habits/habit-1'), () => json(habit({ ownedByCaller: false, visibility: 'team-shared' }))]);

    const { container } = render(HabitPage);

    await waitFor(() => expect(screen.getByText(/Only its owner can change or log it/)).toBeTruthy());
    expect(screen.queryByRole('heading', { name: 'Edit' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Done' })).toBeNull();
    // Only the owner sees a streak: a teammate's is never read or shown.
    expect(fetch).toHaveBeenCalledTimes(1);
    expect(container.querySelector('tp-streak')).toBeNull();
  });

  it('explains a 404 without saying whether the habit exists', async () => {
    stubRoutes([method('GET', '/api/habits/habit-1'), () => problem(404)]);

    render(HabitPage);

    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe("This habit doesn't exist or isn't shared with you."));
  });

  it('logs a day and shows the stored status', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      STREAK,
      [method('PUT', '/api/tracking/habits/habit-1/entries/'), () => json(entry({ activityDate: today, status: 'done' }), 201)],
    );
    const { container } = render(HabitPage);
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);

    await waitFor(() => expect(container.querySelector('.day tp-status-badge')!.getAttribute('status')).toBe('done'));
    const put = fetch.mock.calls.find(([, init]) => init?.method === 'PUT')!;
    expect(String(put[0])).toBe(`/api/tracking/habits/habit-1/entries/${today}`);
    expect(put[1]!.body).toBe('{"status":"done"}');
  });

  it('keeps the old status on a 503 and offers Retry, which sends again', async () => {
    let attempts = 0;
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([entry({ activityDate: today, status: 'missed' })])],
      STREAK,
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        () => (++attempts === 1 ? problem(503) : json(entry({ activityDate: today, status: 'done', previousStatus: 'missed' }))),
      ],
    );
    const { container } = render(HabitPage);
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);

    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain("Couldn't save. Try again."));
    expect(container.querySelector('.day tp-status-badge')!.getAttribute('status')).toBe('missed');
    await fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(container.querySelector('.day tp-status-badge')!.getAttribute('status')).toBe('done'));
    expect(attempts).toBe(2);
  });

  it('shows a 409 detail and reloads the habit', async () => {
    let reads = 0;
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit(++reads === 1 ? {} : { status: 'completed', completedOn: today }))],
      ['/api/tracking/entries', () => pageOf([])],
      STREAK,
      [method('PUT', '/api/tracking/habits/habit-1/entries/'), () => problem(409, { detail: 'This habit is no longer active.' })],
    );
    render(HabitPage);
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);

    await waitFor(() => expect(reads).toBe(2));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Done' })).toBeNull());
    expect(screen.getByText(/can no longer be logged/)).toBeTruthy();
  });

  it('marks the habit completed after confirmation, shows the date and makes the strip read-only', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      STREAK,
      [method('PUT', '/api/habits/habit-1/status'), () => json(habit({ status: 'completed', completedOn: '2026-11-28' }))],
    );
    render(HabitPage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Mark completed' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Mark completed' }));

    await waitFor(() => expect(screen.getByText(/Completed on 2026-11-28/)).toBeTruthy());
    expect(confirm).toHaveBeenCalled();
    expect(screen.queryByRole('button', { name: 'Done' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Mark completed' })).toBeNull();
    const put = fetch.mock.calls.find(([, init]) => init?.method === 'PUT')!;
    expect(put[1]!.body).toBe('{"status":"completed"}');
  });

  it('does nothing when archiving is not confirmed', async () => {
    vi.stubGlobal('confirm', vi.fn(() => false));
    const fetch = stubRoutes([method('GET', '/api/habits/habit-1'), () => json(habit())], ['/api/tracking/entries', () => pageOf([])], STREAK);
    render(HabitPage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Archive' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Archive' }));

    expect(fetch.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false);
  });
});

describe('habit page streak', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    watchStreak.mockReset();
    watchStreak.mockImplementation(async (_habitId: string, previous: Streak) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('reads the streak for today and shows it near the heading', async () => {
    const gate = deferred<Response>();
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakRoute(() => gate.promise as unknown as Response),
    );

    const { container } = render(HabitPage);

    await waitFor(() => expect(shownStreak(container)?.state).toBe('loading'));
    gate.resolve(json(streak(3, 7)));
    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '3', longest: '7' }));
    const urls = fetch.mock.calls.map(([url]) => String(url));
    expect(urls).toContain(`/api/tracking/habits/habit-1/streak?today=${today}`);
  });

  it('shows "no streak yet" values when the habit has none', async () => {
    stubRoutes([method('GET', '/api/habits/habit-1'), () => json(habit())], ['/api/tracking/entries', () => pageOf([])], STREAK);

    const { container } = render(HabitPage);

    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '0', longest: '0' }));
  });

  it('marks only the streak unavailable on a 503, while the days and the form still work (FR-025)', async () => {
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakRoute(() => problem(503)),
    );

    const { container } = render(HabitPage);

    await waitFor(() => expect(shownStreak(container)?.state).toBe('unavailable'));
    expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8);
    expect(screen.getByRole('heading', { name: 'Edit' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('watches the streak after a log and shows the new value', async () => {
    const watched = deferred<Streak>();
    watchStreak.mockImplementation(() => watched.promise);
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakRoute(() => json(streak(2, 4))),
      [method('PUT', '/api/tracking/habits/habit-1/entries/'), () => json(entry({ activityDate: today, status: 'done' }), 201)],
    );
    const { container } = render(HabitPage);
    await waitFor(() => expect(shownStreak(container)?.state).toBe('ready'));
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);

    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    const [habitId, previous, day, options] = watchStreak.mock.calls[0]!;
    expect([habitId, previous, day]).toEqual(['habit-1', streak(2, 4), today]);
    expect((options as { signal: AbortSignal }).signal.aborted).toBe(false);
    watched.resolve(streak(3, 4));
    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '3', longest: '4' }));
  });

  it('aborts the previous watch on a new log and the last one on leaving the page', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      STREAK,
      [method('PUT', '/api/tracking/habits/habit-1/entries/'), (url) => json(entry({ activityDate: url.split('/').at(-1), status: 'done' }), 201)],
    );
    const { container, unmount } = render(HabitPage);
    await waitFor(() => expect(shownStreak(container)?.state).toBe('ready'));
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[1]!);
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const signal = (n: number) => (watchStreak.mock.calls[n]![3] as { signal: AbortSignal }).signal;
    expect(signal(0).aborted).toBe(true);
    expect(signal(1).aborted).toBe(false);
    unmount();
    expect(signal(1).aborted).toBe(true);
  });

  it('follows every reading when a log replaces a watch that had not finished, so an intermediate value is not kept', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakRoute(() => json(streak(2, 2))),
      [method('PUT', '/api/tracking/habits/habit-1/entries/'), (url) => json(entry({ activityDate: url.split('/').at(-1), status: 'done' }), 201)],
    );
    const { container } = render(HabitPage);
    await waitFor(() => expect(shownStreak(container)?.state).toBe('ready'));
    await waitFor(() => expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8));

    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[0]!);
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    await fireEvent.click(screen.getAllByRole('button', { name: 'Done' })[1]!);
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const options = (n: number) => watchStreak.mock.calls[n]![3] as { follow?: (s: Streak) => void };
    expect(options(0).follow).toBeUndefined();
    const follow = options(1).follow!;
    follow(streak(3, 3));
    await waitFor(() => expect(shownStreak(container)?.current).toBe('3'));
    follow(streak(4, 4));
    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '4', longest: '4' }));
  });
});

describe('new habit page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows each field error from a 400 under its field', async () => {
    stubRoutes([method('POST', '/api/habits'), () => problem(400, { errors: { name: ['Enter a name of up to 80 characters.'], activityType: ['Choose an activity type.'] } })]);
    render(NewHabitPage);

    await fireEvent.click(screen.getByRole('button', { name: 'Create habit' }));

    await waitFor(() => expect(screen.getAllByText(/Enter a name of up to 80 characters\./).length).toBeGreaterThan(0));
    expect(document.getElementById('activityType-error')?.textContent).toBe('Choose an activity type.');
  });

  it('goes to the new habit after creating it', async () => {
    stubRoutes([method('POST', '/api/habits'), () => json(habit({ id: 'habit-9' }), 201)]);
    render(NewHabitPage);
    await fireEvent.input(screen.getByLabelText('Name'), { target: { value: 'Drink water' } });
    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'hydration' } });

    await fireEvent.click(screen.getByRole('button', { name: 'Create habit' }));

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/habits/habit-9'));
  });
});
