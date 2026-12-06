// The challenge list: URL-mirrored filters, the 250 ms re-read, stale answers and the list states
// (specs/005-challenges-leaderboards-badges FR-025, contracts/web-routes.md "States on each page"),
// with axe checks of the filled and failed list.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/challenges'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import ChallengesPage from '../routes/(app)/challenges/+page.svelte';
import { localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { deferred, method, pageOf, problem, sessionResponse, stubRoutes } from './support';
import { HTTP_STATUS, RELOAD_DELAY_MS } from '#lib/core/constants.ts';
import { SETTLE_MS } from './constants.ts';

const today = localToday();

function challenge(overrides: Record<string, unknown> = {}) {
  return {
    id: 'c-1',
    name: 'January Move',
    description: null,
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

const listRequest = method('GET', '/api/challenges?');
const listUrls = (fetch: ReturnType<typeof stubRoutes>) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/challenges?'));

describe('challenge list page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse());
    goto.mockReset();
    page.url = new URL('http://localhost/challenges');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

  it('reads active and upcoming challenges for today by default, without touching the URL', async () => {
    const fetch = stubRoutes([listRequest, () => pageOf([])]);

    render(ChallengesPage);

    await waitFor(() => expect(listUrls(fetch).length).toBe(1));
    expect(listUrls(fetch)[0]).toBe(`/api/challenges?today=${today}&status=active&status=upcoming&page=1&pageSize=20`);
    expect((screen.getByLabelText('Active') as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText('Upcoming') as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText('Ended') as HTMLInputElement).checked).toBe(false);
    expect(goto).not.toHaveBeenCalled();
  });

  it('restores every filter from the URL and sends it to the API', async () => {
    page.url = new URL('http://localhost/challenges?status=ended&type=sleep&from=2026-11-01&to=2026-11-30&page=2');
    const fetch = stubRoutes([listRequest, () => pageOf([], 0)]);

    render(ChallengesPage);

    await waitFor(() => expect(listUrls(fetch).length).toBe(1));
    expect(listUrls(fetch)[0]).toBe(
      `/api/challenges?today=${today}&status=ended&activityType=sleep&from=2026-11-01&to=2026-11-30&page=2&pageSize=20`,
    );
    expect(((await screen.findByLabelText('Activity type')) as HTMLSelectElement).value).toBe('sleep');
    expect((screen.getByLabelText('From') as HTMLInputElement).value).toBe('2026-11-01');
    expect((screen.getByLabelText('To') as HTMLInputElement).value).toBe('2026-11-30');
    expect(goto).not.toHaveBeenCalled();
  });

  it('writes each change to the URL with replace, and re-reads once after 250 ms', async () => {
    const fetch = stubRoutes([listRequest, () => pageOf([])]);
    render(ChallengesPage);
    await waitFor(() => expect(listUrls(fetch).length).toBe(1));
    const type = await screen.findByLabelText('Activity type');
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] });

    await fireEvent.change(type, { target: { value: 'exercise' } });
    await fireEvent.click(screen.getByLabelText('Ended'));
    expect(goto).toHaveBeenLastCalledWith('/challenges?status=upcoming&status=active&status=ended&type=exercise', {
      replace: true,
      reset: false,
    });
    await vi.advanceTimersByTimeAsync(RELOAD_DELAY_MS - 1);
    expect(listUrls(fetch).length).toBe(1);
    await vi.advanceTimersByTimeAsync(1);
    vi.useRealTimers();

    await waitFor(() => expect(listUrls(fetch).length).toBe(2));
    expect(listUrls(fetch)[1]).toBe(
      `/api/challenges?today=${today}&status=upcoming&status=active&status=ended&activityType=exercise&page=1&pageSize=20`,
    );
  });

  it('mirrors the date range into the URL', async () => {
    const fetch = stubRoutes([listRequest, () => pageOf([])]);
    render(ChallengesPage);
    await waitFor(() => expect(listUrls(fetch).length).toBe(1));

    await fireEvent.change(await screen.findByLabelText('From'), { target: { value: '2026-12-01' } });
    await fireEvent.change(screen.getByLabelText('To'), { target: { value: '2026-12-31' } });

    await waitFor(() =>
      expect(goto).toHaveBeenLastCalledWith('/challenges?from=2026-12-01&to=2026-12-31', {
        replace: true,
        reset: false,
      }),
    );
    await waitFor(() => expect(listUrls(fetch).at(-1)).toContain('from=2026-12-01&to=2026-12-31'));
  });

  it('says so at the To field when the range ends before it starts, and reads nothing', async () => {
    page.url = new URL('http://localhost/challenges?from=2026-12-10&to=2026-12-01');
    const fetch = stubRoutes([listRequest, () => pageOf([])]);

    render(ChallengesPage);

    await waitFor(() => expect(screen.getByText('End on or after the start date.')).toBeTruthy());
    expect(listUrls(fetch)).toEqual([]);
  });

  it('drops a stale answer that arrives after a newer one', async () => {
    const slow = deferred<Response>();
    let calls = 0;
    stubRoutes([
      listRequest,
      () => {
        calls++;
        return calls === 1
          ? (slow.promise as unknown as Response)
          : pageOf([challenge({ id: 'new', name: 'Sleep month', activityType: 'sleep' })]);
      },
    ]);
    render(ChallengesPage);
    await waitFor(() => expect(calls).toBe(1));

    await fireEvent.change(await screen.findByLabelText('Activity type'), { target: { value: 'sleep' } });
    await waitFor(() => expect(screen.getByRole('link', { name: 'Sleep month' })).toBeTruthy());
    slow.resolve(pageOf([challenge({ id: 'old', name: 'Old answer' })]));
    await new Promise((resolve) => setTimeout(resolve, SETTLE_MS));

    expect(screen.queryByText('Old answer')).toBeNull();
    expect(screen.getByRole('link', { name: 'Sleep month' })).toBeTruthy();
  });

  it('shows each row\'s fields, a link to the challenge and "Joined"', async () => {
    stubRoutes([
      listRequest,
      () =>
        pageOf([
          challenge({ joined: true, canJoin: false }),
          challenge({ id: 'c-2', name: 'Hydration week', activityType: 'hydration', status: 'upcoming' }),
        ]),
    ]);

    const { container } = render(ChallengesPage);

    const link = await waitFor(() => screen.getByRole('link', { name: 'January Move' }));
    expect(link.getAttribute('href')).toBe('/challenges/c-1');
    const first = link.closest('li')!;
    expect(first.textContent).toContain('Exercise');
    expect(first.textContent).toContain('2026-12-01 to 2026-12-30');
    expect(first.textContent).toContain('2 days');
    expect(first.textContent).toContain('Active');
    expect(first.textContent).toContain('Last day to join');
    expect(first.textContent).toContain('2026-12-29');
    expect(first.textContent).toContain('Joined');
    const second = screen.getByRole('link', { name: 'Hydration week' }).closest('li')!;
    expect(second.textContent).toContain('Upcoming');
    expect(second.textContent).not.toContain('Joined');
    await expectNoSeriousViolations(container);
  });

  it('shows "Loading challenges…" until the list arrives', async () => {
    const gate = deferred<Response>();
    stubRoutes([listRequest, () => gate.promise as unknown as Response]);

    render(ChallengesPage);

    expect(await screen.findByText('Loading challenges…')).toBeTruthy();
    gate.resolve(pageOf([]));
    await waitFor(() => expect(screen.getByText('No challenges match these filters.')).toBeTruthy());
  });

  it('shows the error with a retry that reads again', async () => {
    let calls = 0;
    stubRoutes([listRequest, () => (++calls === 1 ? problem(HTTP_STATUS.unavailable) : pageOf([challenge()]))]);

    const { container } = render(ChallengesPage);

    await waitFor(() => expect(screen.getByRole('status').textContent).toContain('Something went wrong. Try again.'));
    await expectNoSeriousViolations(container);
    await fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByRole('link', { name: 'January Move' })).toBeTruthy());
  });

  it('links to the badge collection', async () => {
    stubRoutes([listRequest, () => pageOf([])]);

    render(ChallengesPage);

    expect((await screen.findByRole('link', { name: 'Badges' })).getAttribute('href')).toBe('/challenges/badges');
  });
});
