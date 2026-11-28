// The habit page: owner and teammate views, 404, the day strip, retry on 503, conflicts and completion
// (specs/003 contracts/web-routes.md, FR-015, FR-031).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits/habit-1'), params: { habitId: 'habit-1' } as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import HabitPage from '../routes/(app)/habits/[habitId]/+page.svelte';
import NewHabitPage from '../routes/(app)/habits/new/+page.svelte';
import { localToday } from '#lib/dates.ts';
import { session } from '#lib/session.svelte.ts';
import { entry, habit, json, method, pageOf, problem, sessionResponse, stubRoutes } from './support';

const today = localToday();

describe('habit page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    vi.stubGlobal('confirm', vi.fn(() => true));
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows the owner the edit form, the fixed activity type and 8 loggable days', async () => {
    const fetch = stubRoutes(
      [method('GET', '/api/habits/habit-1'), () => json(habit())],
      ['/api/tracking/entries', () => pageOf([entry({ activityDate: today, status: 'missed' })])],
    );

    const { container } = render(HabitPage);

    await waitFor(() => expect(screen.getByRole('heading', { name: 'Edit' })).toBeTruthy());
    expect(screen.getByText("Hydration (can't be changed)")).toBeTruthy();
    expect(screen.getByRole('button', { name: 'Mark completed' })).toBeTruthy();
    await waitFor(() => expect(container.querySelectorAll('.day').length).toBe(8));
    expect(container.querySelector('.day tp-status-badge')!.getAttribute('status')).toBe('missed');
    expect(String(fetch.mock.calls.at(-1)![0])).toContain(`habitId=habit-1&from=`);
    expect(screen.getAllByRole('button', { name: 'Done' }).length).toBe(8);
  });

  it('shows a teammate a read-only view with no controls', async () => {
    const fetch = stubRoutes([method('GET', '/api/habits/habit-1'), () => json(habit({ ownedByCaller: false, visibility: 'team-shared' }))]);

    render(HabitPage);

    await waitFor(() => expect(screen.getByText(/Only its owner can change or log it/)).toBeTruthy());
    expect(screen.queryByRole('heading', { name: 'Edit' })).toBeNull();
    expect(screen.queryByRole('button', { name: 'Done' })).toBeNull();
    expect(fetch).toHaveBeenCalledTimes(1);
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
    const fetch = stubRoutes([method('GET', '/api/habits/habit-1'), () => json(habit())], ['/api/tracking/entries', () => pageOf([])]);
    render(HabitPage);
    await waitFor(() => expect(screen.getByRole('button', { name: 'Archive' })).toBeTruthy());

    await fireEvent.click(screen.getByRole('button', { name: 'Archive' }));

    expect(fetch.mock.calls.some(([, init]) => init?.method === 'PUT')).toBe(false);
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
