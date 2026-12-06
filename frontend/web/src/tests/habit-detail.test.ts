// The habit page: owner and teammate views, 404, the week ribbon, retry on 503, conflicts and
// completion through the confirmation dialog (specs/003 contracts/web-routes.md, FR-015, FR-031;
// slice 10 FR-011), and the owner's streak (specs/004 contracts/web-routes.md, FR-023 to FR-025).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import type { Streak } from '#lib/api/types.ts';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits/habit-1'), params: { habitId: 'habit-1' } as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));
const { watchStreak } = vi.hoisted(() => ({ watchStreak: vi.fn() }));
// A watchStreak the tests control (its timing is covered by streaks.test.ts).
vi.mock('#lib/streaks/watch.ts', async (importOriginal) => ({
  ...(await importOriginal<typeof import('#lib/streaks/watch.ts')>()),
  watchStreak,
}));

import HabitPage from '../routes/(app)/habits/[habitId]/+page.svelte';
import NewHabitPage from '../routes/(app)/habits/new/+page.svelte';
import { expectNoSeriousViolations } from './a11y.ts';
import { localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import {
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
import { RIBBON_DAYS } from '#lib/habits/constants.ts';
import { WATCH_OPTIONS_ARG, YESTERDAY_INDEX } from './constants.ts';

const today = localToday();

const streak = (figures: Pick<Streak, 'currentStreak' | 'longestStreak'>): Streak => ({
  habitId: 'habit-1',
  ...figures,
});

/** GET the owner's streak for habit-1, answered with `respond` (no streak by default). */
const streakRoute = (respond: () => Response = () => json(streak({ currentStreak: 0, longestStreak: 0 }))): Route => [
  method('GET', '/api/tracking/habits/habit-1/streak'),
  respond,
];
const streakReply = streakRoute();

/** The tp-streak in the page header: its state and its two values. */
function shownStreak(container: HTMLElement) {
  const el = container.querySelector('tp-page-header tp-streak');
  return (
    el && { state: el.getAttribute('state'), current: el.getAttribute('current'), longest: el.getAttribute('longest') }
  );
}

/** The ribbon's days, oldest first: today is the last. */
const ribbonDays = (container: HTMLElement) => [
  ...container.querySelectorAll<HTMLElement>('tp-week-ribbon [role="radio"]'),
];

/** A ribbon day's status as announced ("done", "missed" or "not logged"); today by default. */
function statusOf(container: HTMLElement, index = -1): string | undefined {
  return ribbonDays(container).at(index)?.getAttribute('aria-label')?.split(', ')[1];
}

/** Clicks the `index`-th button named `name` once it is rendered and enabled. */
async function press(name: string, index = 0) {
  const button = await waitFor(() => {
    const found = screen.getAllByRole('button', { name })[index] as HTMLButtonElement;
    expect(found.disabled).toBe(false);
    return found;
  });
  await fireEvent.click(button);
}

/** Selects yesterday on the ribbon, then logs it done. */
async function logYesterday(container: HTMLElement) {
  await fireEvent.click(ribbonDays(container).at(YESTERDAY_INDEX)!);
  await waitFor(() => expect(ribbonDays(container).at(YESTERDAY_INDEX)!.getAttribute('aria-checked')).toBe('true'));
  await press('Done');
}

describe('habit page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    watchStreak.mockReset();
    watchStreak.mockImplementation(async (_habitId: string, previous: Streak) => previous);
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the owner the edit form, the fixed activity type and the 7-day ribbon', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([entry({ activityDate: today, status: 'missed' })])],
      streakReply,
    );

    const { container } = render(HabitPage);

    expect(await screen.findByRole('heading', { name: 'Edit' })).toBeTruthy();
    expect((screen.getByLabelText(/Activity type/) as HTMLInputElement).value).toBe("Hydration (can't be changed)");
    expect(await screen.findByRole('button', { name: 'Mark completed' })).toBeTruthy();
    await waitFor(() => expect(ribbonDays(container).length).toBe(RIBBON_DAYS));
    expect(statusOf(container)).toBe('missed');
    expect(ribbonDays(container).every((day) => day.getAttribute('aria-disabled') === null)).toBe(true);
    expect(
      fetch.mock.calls.some(([url]) => String(url).startsWith('/api/tracking/entries?habitId=habit-1&from=')),
    ).toBe(true);
    expect(await screen.findByRole('button', { name: 'Done' })).toBeTruthy();
    await expectNoSeriousViolations(container);
  });

  it('shows a teammate a read-only view with no controls', async () => {
    const fetch = stubRoutes([
      method('GET', '/api/habits/habit-1'),
      () => json(habit({ ownedByCaller: false, visibility: 'team-shared' })),
    ]);

    const { container } = render(HabitPage);

    await waitFor(() => expect(screen.getByText(/Only its owner can change or log it/)).toBeTruthy());
    expect(screen.queryByRole('heading', { name: 'Edit' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Done' })).toBeNull();
    // Only the owner sees a streak: a teammate's is never read or shown.
    expect(fetch).toHaveBeenCalledTimes(1);
    expect(container.querySelector('tp-streak')).toBeNull();
    await expectNoSeriousViolations(container);
  });

  it('explains a 404 without saying whether the habit exists', async () => {
    stubRoutes([method('GET', '/api/habits/habit-1'), () => problem(HTTP_STATUS.notFound)]);

    const { container } = render(HabitPage);

    await waitFor(() =>
      expect(screen.getByRole('alert').textContent).toBe("This habit doesn't exist or isn't shared with you."),
    );
    await expectNoSeriousViolations(container);
  });

  it('logs a day and shows the stored status', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakReply,
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        () => json(entry({ activityDate: today, status: 'done' }), HTTP_STATUS.created),
      ],
    );
    const { container } = render(HabitPage);

    await press('Done');

    await waitFor(() => expect(statusOf(container)).toBe('done'));
    const put = fetch.mock.calls.find(([, init]) => init?.method === 'PUT')!;
    expect(String(put[0])).toBe(`/api/tracking/habits/habit-1/entries/${today}`);
    expect(put[1]!.body).toBe('{"status":"done"}');
  });

  it('keeps the old status on a 503 and offers Retry, which sends again', async () => {
    let attempts = 0;
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([entry({ activityDate: today, status: 'missed' })])],
      streakReply,
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        () =>
          ++attempts === 1
            ? problem(HTTP_STATUS.unavailable)
            : json(entry({ activityDate: today, status: 'done', previousStatus: 'missed' })),
      ],
    );
    const { container } = render(HabitPage);

    await press('Done');

    await waitFor(() => expect(screen.getByRole('alert').textContent).toContain("Couldn't save. Try again."));
    expect(statusOf(container)).toBe('missed');
    await press('Retry');
    await waitFor(() => expect(statusOf(container)).toBe('done'));
    expect(attempts).toBe(2);
  });

  it('shows a 409 detail and reloads the habit', async () => {
    let reads = 0;
    stubRoutes(
      [
        method('GET', '/api/habits/habit-1'),
        () => json(habit(++reads === 1 ? {} : { status: 'completed', completedOn: today })),
      ],
      ['/api/tracking/entries', () => pageOf([])],
      streakReply,
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        () => problem(HTTP_STATUS.conflict, { detail: 'This habit is no longer active.' }),
      ],
    );
    const { container } = render(HabitPage);

    await press('Done');

    await waitFor(() => expect(reads).toBe(2));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Done' })).toBeNull());
    expect(screen.getByText(/can no longer be logged/)).toBeTruthy();
    await waitFor(() =>
      expect(ribbonDays(container).every((day) => day.getAttribute('aria-disabled') === 'true')).toBe(true),
    );
  });

  it('marks the habit completed after confirmation, shows the date and makes the ribbon read-only', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakReply,
      [
        method('PUT', '/api/habits/habit-1/status'),
        () => json(habit({ status: 'completed', completedOn: '2026-11-28' })),
      ],
    );
    const { container } = render(HabitPage);

    await press('Mark completed');
    await waitFor(() => expect(container.querySelector('tp-confirm-dialog')!.hasAttribute('open')).toBe(true));
    expect(screen.getByRole('heading', { name: 'Mark this habit as completed?' })).toBeTruthy();
    await expectNoSeriousViolations(container);
    expect(fetch.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false);
    await press('Complete habit');

    await waitFor(() => expect(screen.getByText(/Completed on 2026-11-28/)).toBeTruthy());
    expect(screen.queryByRole('button', { name: 'Done' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Mark completed' })).toBeNull();
    const put = fetch.mock.calls.find(([, init]) => init?.method === 'PUT')!;
    expect(put[1]!.body).toBe('{"status":"completed"}');
  });

  it('does nothing when archiving is cancelled', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakReply,
    );
    const { container } = render(HabitPage);

    await press('Archive');
    await waitFor(() => expect(container.querySelector('tp-confirm-dialog')!.hasAttribute('open')).toBe(true));
    await press('Cancel');

    await waitFor(() => expect(container.querySelector('tp-confirm-dialog')!.hasAttribute('open')).toBe(false));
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
    gate.resolve(json(streak({ currentStreak: 3, longestStreak: 7 })));
    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '3', longest: '7' }));
    const urls = fetch.mock.calls.map(([url]) => String(url));
    expect(urls).toContain(`/api/tracking/habits/habit-1/streak?today=${today}`);
  });

  it('shows "no streak yet" values when the habit has none', async () => {
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakReply,
    );

    const { container } = render(HabitPage);

    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '0', longest: '0' }));
  });

  it('marks only the streak unavailable on a 503, while the days and the form still work (FR-025)', async () => {
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakRoute(() => problem(HTTP_STATUS.unavailable)),
    );

    const { container } = render(HabitPage);

    await waitFor(() => expect(shownStreak(container)?.state).toBe('unavailable'));
    expect(await screen.findByRole('button', { name: 'Done' })).toBeTruthy();
    expect(screen.getByRole('heading', { name: 'Edit' })).toBeTruthy();
    expect(screen.queryByRole('alert')).toBeNull();
  });

  it('watches the streak after a log and shows the new value', async () => {
    const watched = deferred<Streak>();
    watchStreak.mockImplementation(() => watched.promise);
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakRoute(() => json(streak({ currentStreak: 2, longestStreak: 4 }))),
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        () => json(entry({ activityDate: today, status: 'done' }), HTTP_STATUS.created),
      ],
    );
    const { container } = render(HabitPage);
    await waitFor(() => expect(shownStreak(container)?.state).toBe('ready'));

    await press('Done');

    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    const [habitId, previous, day, options] = watchStreak.mock.calls[0]!;
    expect([habitId, previous, day]).toEqual(['habit-1', streak({ currentStreak: 2, longestStreak: 4 }), today]);
    expect((options as { signal: AbortSignal }).signal.aborted).toBe(false);
    watched.resolve(streak({ currentStreak: 3, longestStreak: 4 }));
    await waitFor(() => expect(shownStreak(container)).toEqual({ state: 'ready', current: '3', longest: '4' }));
  });

  it('aborts the previous watch on a new log and the last one on leaving the page', async () => {
    watchStreak.mockImplementation(() => new Promise(() => {}));
    stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([])],
      streakReply,
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        (url) => json(entry({ activityDate: url.split('/').at(-1), status: 'done' }), HTTP_STATUS.created),
      ],
    );
    const { container, unmount } = render(HabitPage);
    await waitFor(() => expect(shownStreak(container)?.state).toBe('ready'));

    await press('Done');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    await logYesterday(container);
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const signal = (n: number) => (watchStreak.mock.calls[n]![WATCH_OPTIONS_ARG] as { signal: AbortSignal }).signal;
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
      streakRoute(() => json(streak({ currentStreak: 2, longestStreak: 2 }))),
      [
        method('PUT', '/api/tracking/habits/habit-1/entries/'),
        (url) => json(entry({ activityDate: url.split('/').at(-1), status: 'done' }), HTTP_STATUS.created),
      ],
    );
    const { container } = render(HabitPage);
    await waitFor(() => expect(shownStreak(container)?.state).toBe('ready'));

    await press('Done');
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(1));
    await logYesterday(container);
    await waitFor(() => expect(watchStreak).toHaveBeenCalledTimes(2));

    const options = (n: number) => watchStreak.mock.calls[n]![WATCH_OPTIONS_ARG] as { follow?: (s: Streak) => void };
    expect(options(0).follow).toBeUndefined();
    const follow = options(1).follow!;
    follow(streak({ currentStreak: 3, longestStreak: 3 }));
    await waitFor(() => expect(shownStreak(container)?.current).toBe('3'));
    follow(streak({ currentStreak: 4, longestStreak: 4 }));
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
    stubRoutes([
      method('POST', '/api/habits'),
      () =>
        problem(HTTP_STATUS.badRequest, {
          errors: { name: ['Enter a name of up to 80 characters.'], activityType: ['Choose an activity type.'] },
        }),
    ]);
    const { container } = render(NewHabitPage);

    await press('Create habit');

    await waitFor(() => expect(screen.getAllByText(/Enter a name of up to 80 characters\./).length).toBeGreaterThan(0));
    expect(document.getElementById('activityType-error')?.textContent).toBe('Choose an activity type.');
    expect(screen.getByRole('link', { name: /^Activity type:/ }).getAttribute('href')).toBe('#activityType');
    await expectNoSeriousViolations(container);
  });

  it('preselects the activity type a challenge page passes', async () => {
    page.url = new URL('http://localhost/habits/new?activityType=sleep');
    render(NewHabitPage);

    expect(((await screen.findByLabelText(/^Activity type/)) as HTMLSelectElement).value).toBe('sleep');
    page.url = new URL('http://localhost/habits/habit-1');
  });

  it('goes to the new habit after creating it', async () => {
    stubRoutes([method('POST', '/api/habits'), () => json(habit({ id: 'habit-9' }), HTTP_STATUS.created)]);
    render(NewHabitPage);
    await fireEvent.input(await screen.findByLabelText(/^Name/), { target: { value: 'Drink water' } });
    await fireEvent.change(screen.getByLabelText(/^Activity type/), { target: { value: 'hydration' } });

    await press('Create habit');

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/habits/habit-9'));
  });
});
