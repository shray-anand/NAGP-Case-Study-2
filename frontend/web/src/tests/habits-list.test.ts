// The habit list: URL-driven filters, the debounced search and the cards (specs/003 contracts/web-routes.md, FR-030).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import HabitsPage from '../routes/(app)/habits/+page.svelte';
import { session } from '#lib/session.svelte.ts';
import { habit, pageOf, sessionResponse, stubRoutes } from './support';

const lastListUrl = (fetch: ReturnType<typeof stubRoutes>) => String(fetch.mock.calls.at(-1)![0]);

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
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)]);

    render(HabitsPage);

    await waitFor(() => expect(fetch).toHaveBeenCalled());
    expect(lastListUrl(fetch)).toBe('/api/habits?q=walk&activityType=exercise&status=active&status=archived&page=2&pageSize=20');
    expect((screen.getByLabelText('Search') as HTMLInputElement).value).toBe('walk');
    expect((screen.getByLabelText('Activity type') as HTMLSelectElement).value).toBe('exercise');
    expect((screen.getByLabelText('Archived') as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText('Completed') as HTMLInputElement).checked).toBe(false);
    expect(goto).not.toHaveBeenCalled();
  });

  it('writes a type change to the URL without a history entry and reloads', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)]);
    render(HabitsPage);
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(1));

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/habits?type=sleep', { replace: true, reset: false }));
    await waitFor(() => expect(lastListUrl(fetch)).toContain('activityType=sleep'));
  });

  it('debounces the search by 250 ms', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)]);
    render(HabitsPage);
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(1));

    await fireEvent.input(screen.getByLabelText('Search'), { target: { value: 'w' } });
    await fireEvent.input(screen.getByLabelText('Search'), { target: { value: 'walk' } });
    expect(goto).not.toHaveBeenCalled();

    await waitFor(() => expect(goto).toHaveBeenCalledWith('/habits?q=walk', { replace: true, reset: false }));
    expect(goto).toHaveBeenCalledTimes(1);
  });

  it('repeats status in the URL when the archived box is ticked', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([], 0)]);
    render(HabitsPage);
    await waitFor(() => expect(fetch).toHaveBeenCalledTimes(1));

    await fireEvent.click(screen.getByLabelText('Archived'));

    await waitFor(() =>
      expect(goto).toHaveBeenCalledWith('/habits?status=active&status=completed&status=archived', { replace: true, reset: false }),
    );
  });

  it('shows each habit as a card that links to it', async () => {
    stubRoutes(['/api/habits', () => pageOf([habit({ id: 'h-1', name: 'Lunchtime walk', activityType: 'exercise', visibility: 'team-shared' })])]);

    const { container } = render(HabitsPage);

    await waitFor(() => expect(container.querySelector('tp-habit-card')).not.toBeNull());
    const card = container.querySelector('tp-habit-card')!;
    expect(card.getAttribute('href')).toBe('/habits/h-1');
    expect(card.getAttribute('activity-type')).toBe('Exercise');
  });

  it('invites a member with no habits to create one', async () => {
    stubRoutes(['/api/habits', () => pageOf([], 0)]);

    render(HabitsPage);

    await waitFor(() => expect(screen.getByText(/You have no habits yet/)).toBeTruthy());
    expect(screen.getByRole('link', { name: 'Create your first habit' }).getAttribute('href')).toBe('/habits/new');
  });
});
