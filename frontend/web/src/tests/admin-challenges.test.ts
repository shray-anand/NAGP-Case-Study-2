// The challenge administration page (specs/005-challenges-leaderboards-badges US1, contracts/web-routes.md,
// data-model.md section 18 AppChallengeState), and the administration index, with axe checks.
import { fireEvent, render, screen, waitFor, within } from '@testing-library/svelte';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

vi.mock('$app/navigation', () => ({ goto: vi.fn() }));

import AdminChallenges from '../routes/(app)/admin/challenges/+page.svelte';
import AdminPage from '../routes/(app)/admin/+page.svelte';
import { localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { json, method, pageOf, problem, sessionResponse, stubRoutes } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';

const today = localToday();

/** Clicks the button named `name` once it is rendered and enabled. */
async function press(name: string) {
  const button = await waitFor(() => {
    const found = screen.getByRole('button', { name }) as HTMLButtonElement;
    expect(found.disabled).toBe(false);
    return found;
  });
  await fireEvent.click(button);
}

function challenge(overrides: Record<string, unknown> = {}) {
  return {
    id: 'c-1',
    name: 'January Move',
    description: null,
    activityType: 'exercise',
    startDate: today,
    endDate: '2099-01-01',
    target: 2,
    status: 'active',
    lastDayToJoin: '2098-12-31',
    joined: false,
    canJoin: true,
    ...overrides,
  };
}

const listPath = '/api/challenges?';
const listUrls = (fetch: ReturnType<typeof stubRoutes>) =>
  fetch.mock.calls
    .map(([url, init]) => [String(url), (init as RequestInit | undefined)?.method ?? 'GET'] as const)
    .filter(([url, m]) => m === 'GET' && url.startsWith(listPath));

/** The rows of the list as [name, status] pairs. */
function rows(): string[][] {
  const statusColumn = 4;
  const table = screen.getByRole('table');
  return within(table)
    .getAllByRole('row')
    .slice(1)
    .map((row) => [...row.querySelectorAll('td')].map((cell) => cell.textContent?.trim() ?? ''))
    .map((cells) => [cells[0]!, cells[statusColumn]!]);
}

describe('admin challenges page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ role: 'admin' }));
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it('lists challenges of every status for today', async () => {
    const fetch = stubRoutes([
      method('GET', listPath),
      () => pageOf([challenge(), challenge({ id: 'c-2', name: 'Old one', status: 'ended' })]),
    ]);

    const { container } = render(AdminChallenges);

    await waitFor(() =>
      expect(rows()).toEqual([
        ['January Move', 'Active'],
        ['Old one', 'Ended'],
      ]),
    );
    await expectNoSeriousViolations(container);
    expect(listUrls(fetch)[0]![0]).toBe(
      `/api/challenges?today=${today}&status=upcoming&status=active&status=ended&page=1&pageSize=20`,
    );
  });

  it('shows each 400 field error under its field, and nothing is listed as created', async () => {
    stubRoutes(
      [method('GET', listPath), () => pageOf([])],
      [
        method('POST', '/api/challenges'),
        () =>
          problem(HTTP_STATUS.badRequest, {
            errors: {
              name: ['Enter a name of up to 80 characters.'],
              startDate: ["The challenge can't start in the past."],
              endDate: ['End on or after the start date.'],
              target: ['Choose a target from 1 to 30 days.'],
              activityType: ['Choose an activity type.'],
            },
          }),
      ],
    );
    const { container } = render(AdminChallenges);
    await waitFor(() => expect(screen.getByText('No challenges yet.')).toBeTruthy());

    await press('Create challenge');

    await waitFor(() =>
      expect(container.querySelector('#name-error')?.textContent).toBe('Enter a name of up to 80 characters.'),
    );
    expect(container.querySelector('#startDate-error')?.textContent).toBe("The challenge can't start in the past.");
    expect(container.querySelector('#endDate-error')?.textContent).toBe('End on or after the start date.');
    expect(container.querySelector('#target-error')?.textContent).toBe('Choose a target from 1 to 30 days.');
    expect(container.querySelector('#activityType-error')?.textContent).toBe('Choose an activity type.');
    expect(screen.queryByText(/^Created/)).toBeNull();
    await expectNoSeriousViolations(container);
  });

  it('shows a today error as a form message', async () => {
    stubRoutes(
      [method('GET', listPath), () => pageOf([])],
      [
        method('POST', '/api/challenges'),
        () => problem(HTTP_STATUS.badRequest, { errors: { today: ["Send today's date from your device."] } }),
      ],
    );
    render(AdminChallenges);
    await waitFor(() => expect(screen.getByText('No challenges yet.')).toBeTruthy());

    await press('Create challenge');

    await waitFor(() => expect(screen.getByText("Send today's date from your device.")).toBeTruthy());
  });

  it('creates a challenge with today and the fields, then shows it in the list', async () => {
    let created = false;
    const fetch = stubRoutes(
      [method('GET', listPath), () => pageOf(created ? [challenge()] : [])],
      [
        method('POST', '/api/challenges'),
        () => {
          created = true;
          return json(challenge(), HTTP_STATUS.created);
        },
      ],
    );
    render(AdminChallenges);
    await waitFor(() => expect(screen.getByText('No challenges yet.')).toBeTruthy());

    await fireEvent.input(await screen.findByLabelText(/^Name/), { target: { value: 'January Move' } });
    await fireEvent.change(await screen.findByLabelText(/^Activity type/), { target: { value: 'exercise' } });
    await fireEvent.input(await screen.findByLabelText(/^End date/), { target: { value: '2099-01-01' } });
    await fireEvent.input(await screen.findByLabelText(/^Target days/), { target: { value: '2' } });
    await press('Create challenge');

    await waitFor(() => expect(screen.getByText('Created “January Move”.')).toBeTruthy());
    await waitFor(() => expect(rows()).toEqual([['January Move', 'Active']]));
    const post = fetch.mock.calls.find(([, init]) => (init as RequestInit | undefined)?.method === 'POST')!;
    expect(String(post[0])).toBe(`/api/challenges?today=${today}`);
    expect(JSON.parse(String((post[1] as RequestInit).body))).toEqual({
      name: 'January Move',
      description: null,
      activityType: 'exercise',
      startDate: today,
      endDate: '2099-01-01',
      target: 2,
    });
  });

  it('asks before deleting, and does nothing when the administrator cancels', async () => {
    const fetch = stubRoutes([method('GET', listPath), () => pageOf([challenge()])]);
    const { container } = render(AdminChallenges);
    await waitFor(() => expect(rows().length).toBe(1));

    await press('Delete January Move');

    expect(await screen.findByRole('heading', { name: 'Delete “January Move”?' })).toBeTruthy();
    await expectNoSeriousViolations(container);
    await press('Cancel');
    expect(fetch.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === 'DELETE')).toBe(false);
  });

  it('removes the row after a confirmed delete answered 204', async () => {
    let deleted = false;
    const fetch = stubRoutes(
      [method('GET', listPath), () => pageOf(deleted ? [] : [challenge()])],
      [
        method('DELETE', '/api/challenges/c-1'),
        () => {
          deleted = true;
          return new Response(null, { status: 204 });
        },
      ],
    );
    render(AdminChallenges);
    await waitFor(() => expect(rows().length).toBe(1));

    await press('Delete January Move');
    await press('Delete challenge');

    await waitFor(() => expect(screen.getByText('No challenges yet.')).toBeTruthy());
    expect(
      fetch.mock.calls.some(
        ([url, init]) => String(url) === '/api/challenges/c-1' && (init as RequestInit).method === 'DELETE',
      ),
    ).toBe(true);
  });

  it("explains in the row why a challenge with participants can't be deleted (409)", async () => {
    stubRoutes(
      [method('GET', listPath), () => pageOf([challenge()])],
      [method('DELETE', '/api/challenges/c-1'), () => problem(HTTP_STATUS.conflict, { detail: 'x' })],
    );
    render(AdminChallenges);
    await waitFor(() => expect(rows().length).toBe(1));

    await press('Delete January Move');
    await press('Delete challenge');

    const row = await waitFor(() =>
      screen.getByText("People have joined this challenge, so it can't be deleted.").closest('tr'),
    );
    expect(row?.textContent).toContain('January Move');
    expect(rows().length).toBe(1);
  });
});

describe('administration page', () => {
  it('links to Challenges beside Teams and Users', async () => {
    const { container } = render(AdminPage);
    expect(screen.getByRole('link', { name: 'Challenges' }).getAttribute('href')).toBe('/admin/challenges');
    expect(screen.getByRole('link', { name: 'Teams' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'Users' })).toBeTruthy();
    expect(await screen.findByRole('heading', { level: 1, name: 'Administration' })).toBeTruthy();
    await expectNoSeriousViolations(container);
  });
});
