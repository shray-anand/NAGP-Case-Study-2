// The activity history: the habit-name join, URL filters, range errors and the default range
// (specs/003 contracts/web-routes.md, US4, research R13), each page state with an axe check.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/habits/history'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import HistoryPage from '../routes/(app)/habits/history/+page.svelte';
import { addDays, localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { entry, habit, json, pageOf, problem, sessionResponse, stubRoutes } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { LAST_30_DAYS_START } from './constants.ts';

const today = localToday();
const habitId = '0193f1a0-0000-7000-8000-000000000001';

describe('history page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    page.url = new URL('http://localhost/habits/history');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('joins habit names from every page of habits in all three statuses', async () => {
    const fetch = stubRoutes(
      [
        '/api/habits',
        (url) =>
          url.includes('page=2')
            ? json({
                items: [habit({ id: 'old', name: 'Archived stretch', status: 'archived' })],
                page: 2,
                pageSize: 100,
                total: 2,
              })
            : json({ items: [habit({ id: 'new', name: 'Drink water' })], page: 1, pageSize: 100, total: 2 }),
      ],
      [
        '/api/tracking/entries',
        () =>
          pageOf([
            entry({ id: 'e1', habitId: 'new', activityDate: today }),
            entry({ id: 'e2', habitId: 'old', activityDate: addDays(today, -1), status: 'missed' }),
          ]),
      ],
    );

    const { container } = render(HistoryPage);

    await waitFor(() => expect(screen.getByRole('link', { name: 'Archived stretch' })).toBeTruthy());
    expect(screen.getByRole('link', { name: 'Drink water' }).getAttribute('href')).toBe('/habits/new');
    const habitCalls = fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/habits'));
    expect(habitCalls[0]).toBe('/api/habits?status=active&status=completed&status=archived&page=1&pageSize=100');
    expect(habitCalls).toHaveLength(2);
    expect(screen.getByRole('option', { name: 'Archived stretch' })).toBeTruthy();
    await expectNoSeriousViolations(container);
  });

  it('asks for the last 30 days by default and keeps the default out of the URL', async () => {
    const fetch = stubRoutes(['/api/habits', () => pageOf([])], ['/api/tracking/entries', () => pageOf([])]);

    render(HistoryPage);

    await waitFor(() =>
      expect(fetch.mock.calls.some(([url]) => String(url).startsWith('/api/tracking/entries'))).toBe(true),
    );
    const url = String(fetch.mock.calls.find(([u]) => String(u).startsWith('/api/tracking/entries'))![0]);
    expect(url).toContain(`from=${addDays(today, LAST_30_DAYS_START)}&to=${today}`);
    expect(goto).not.toHaveBeenCalled();
  });

  it('restores every filter from the URL and writes changes back', async () => {
    // A past range, so `from` is never the default range's start (today minus 29 days), which the URL leaves out.
    page.url = new URL(
      `http://localhost/habits/history?habit=${habitId}&type=sleep&status=missed&from=2025-11-01&to=2025-11-15&page=2`,
    );
    const fetch = stubRoutes(['/api/habits', () => pageOf([])], ['/api/tracking/entries', () => pageOf([])]);
    render(HistoryPage);
    await waitFor(() =>
      expect(fetch.mock.calls.some(([url]) => String(url).startsWith('/api/tracking/entries'))).toBe(true),
    );
    const first = String(fetch.mock.calls.find(([u]) => String(u).startsWith('/api/tracking/entries'))![0]);
    expect(first).toBe(
      `/api/tracking/entries?habitId=${habitId}&activityType=sleep&status=missed&from=2025-11-01&to=2025-11-15&page=2&pageSize=20`,
    );

    await fireEvent.change(await screen.findByLabelText('Status'), { target: { value: 'done' } });

    await waitFor(() =>
      expect(goto).toHaveBeenCalledWith(
        `/habits/history?habit=${habitId}&type=sleep&status=done&from=2025-11-01&to=2025-11-15`,
        {
          replace: true,
          reset: false,
        },
      ),
    );
  });

  it('shows the message of an invalid range', async () => {
    page.url = new URL('http://localhost/habits/history?from=2026-11-15&to=2026-11-01');
    stubRoutes(
      ['/api/habits', () => pageOf([])],
      [
        '/api/tracking/entries',
        () => problem(HTTP_STATUS.badRequest, { errors: { to: ['Choose a date range of up to one year.'] } }),
      ],
    );

    const { container } = render(HistoryPage);

    await waitFor(() => expect(screen.getByRole('alert').textContent).toBe('Choose a date range of up to one year.'));
    await expectNoSeriousViolations(container);
  });
});
