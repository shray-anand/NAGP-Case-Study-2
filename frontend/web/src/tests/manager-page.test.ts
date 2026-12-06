// The team view: which team, the administrator's picker, the states and the withheld texts
// (specs/006-insights-manager-view US2, contracts/web-routes.md, data-model.md section 14), with axe
// checks of the ready, picker, unavailable and withheld states.
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/manager'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import ManagerPage from '../routes/(app)/manager/+page.svelte';
import { addDays, localToday } from '#lib/core/dates.ts';
import { session } from '#lib/session/session.svelte.ts';
import { expectNoSeriousViolations } from './a11y.ts';
import { deferred, json, pageOf, problem, sessionResponse, stubRoutes, type Route } from './support';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { FULL_PAGE_SIZE, LAST_30_DAYS_START, LAST_7_DAYS_START } from './constants.ts';
import type { ChartElement } from './types.ts';

const today = localToday();
const ownTeam = '0193f1a0-0000-7000-8000-0000000000a1';
const managedTeam = '0193f1a0-0000-7000-8000-0000000000a2';
const otherTeam = '0193f1a0-0000-7000-8000-0000000000a3';
const teamRefs = [
  { id: ownTeam, name: 'Platform' },
  { id: managedTeam, name: 'North' },
  { id: otherTeam, name: 'South' },
];

beforeAll(() => {
  customElements.define(
    'tp-trend-chart',
    class extends HTMLElement {
      #series: unknown[] = [];
      get series() {
        return this.#series;
      }
      set series(value: unknown[]) {
        this.#series = value;
      }
    },
  );
});

const withheldFigure = { withheld: true, contributors: null, done: null, missed: null, completionRate: null };
const shownFigure = { withheld: false, contributors: 3, done: 2, missed: 1, completionRate: 67 };

function analytics(teamId: string, options: { allWithheld?: boolean; sleepWithheld?: boolean } = {}) {
  const from = addDays(today, LAST_30_DAYS_START);
  const dates = Array.from({ length: 30 }, (_, i) => addDays(from, i));
  const figure = options.allWithheld ? withheldFigure : shownFigure;
  return {
    teamId,
    from,
    to: today,
    activityType: null,
    minimumGroupSize: 3,
    total: figure,
    days: dates.map((date) => ({ date, ...figure })),
    activityTypes: ['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition'].map((activityType) => {
      const typeFigure =
        options.allWithheld || (options.sleepWithheld && activityType === 'sleep') || activityType !== 'exercise'
          ? withheldFigure
          : shownFigure;
      return { activityType, total: typeFigure, days: dates.map((date) => ({ date, ...typeFigure })) };
    }),
  };
}

const teamUrls = (fetch: ReturnType<typeof stubRoutes>) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/insights/teams/'));
const charts = (container: HTMLElement) => [...container.querySelectorAll('tp-trend-chart')] as ChartElement[];
const teamList: Route = ['/api/identity/teams', () => pageOf(teamRefs, teamRefs.length, 1, FULL_PAGE_SIZE)];

describe('team view', () => {
  beforeEach(() => {
    session.signOut();
    goto.mockReset();
    page.url = new URL('http://localhost/manager');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows a manager their managed team, by name, with its summary and three charts', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: ownTeam, managed_team_id: managedTeam }));
    const fetch = stubRoutes(teamList, [
      '/api/insights/teams/',
      (url) => json(analytics(url.includes(managedTeam) ? managedTeam : ownTeam)),
    ]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Team view: North'));
    expect(teamUrls(fetch)).toEqual([
      `/api/insights/teams/${managedTeam}?today=${today}&from=${addDays(today, LAST_30_DAYS_START)}&to=${today}`,
    ]);
    await waitFor(() => expect(screen.getByText('Contributors')).toBeTruthy());
    const [overall, perType, done] = charts(container);
    expect(overall!.series[0]!.points[0]).toEqual({ date: addDays(today, LAST_30_DAYS_START), value: 67 });
    expect(perType!.series.map((s) => s.id)).toEqual(['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition']);
    expect(perType!.series[2]!.points[0]).toEqual({
      date: addDays(today, LAST_30_DAYS_START),
      value: null,
      withheld: true,
    });
    expect(done!.getAttribute('kind')).toBe('bar');
    expect(screen.queryByLabelText('Team')).toBeNull();
    await expectNoSeriousViolations(container);
  });

  it('asks an administrator without a team parameter to choose one, and writes the choice to the URL', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: ownTeam }));
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(otherTeam))]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByRole('option', { name: 'South' })).toBeTruthy());
    expect(screen.getByText('Choose a team to see its analytics.')).toBeTruthy();
    const picker = (await screen.findByLabelText('Team')) as HTMLSelectElement;
    await expectNoSeriousViolations(container);
    expect([...picker.options].map((o) => o.textContent)).toEqual(['Choose a team', 'Platform', 'North', 'South']);
    expect(teamUrls(fetch)).toEqual([]);

    await fireEvent.change(screen.getByLabelText('Team'), { target: { value: otherTeam } });

    await waitFor(() =>
      expect(goto).toHaveBeenLastCalledWith(`/manager?team=${otherTeam}`, { replace: true, reset: false }),
    );
    await waitFor(() => expect(teamUrls(fetch).length).toBe(1));
    expect(teamUrls(fetch)[0]).toContain(`/api/insights/teams/${otherTeam}?`);
  });

  it('reads the team named in the URL for an administrator', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: ownTeam }));
    page.url = new URL(`http://localhost/manager?team=${managedTeam}&range=7`);
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(managedTeam))]);
    render(ManagerPage);

    await waitFor(() => expect(teamUrls(fetch).length).toBe(1));
    expect(teamUrls(fetch)[0]).toBe(
      `/api/insights/teams/${managedTeam}?today=${today}&from=${addDays(today, LAST_7_DAYS_START)}&to=${today}`,
    );
    expect(goto).not.toHaveBeenCalled();
  });

  it('draws the charts as loading, then ready', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: ownTeam, managed_team_id: managedTeam }));
    const slow = deferred<Response>();
    stubRoutes(teamList, ['/api/insights/teams/', () => slow.promise as unknown as Response]);
    const { container } = render(ManagerPage);

    const chartCount = 3;
    await waitFor(() => expect(charts(container).length).toBe(chartCount));
    expect(charts(container).map((c) => c.getAttribute('state'))).toEqual(['loading', 'loading', 'loading']);
    slow.resolve(json(analytics(managedTeam)));
    await waitFor(() => expect(charts(container)[0]!.getAttribute('state')).toBe('ready'));
  });

  it('marks the charts unavailable on a 503 and retries', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: ownTeam, managed_team_id: managedTeam }));
    let calls = 0;
    stubRoutes(teamList, [
      '/api/insights/teams/',
      () => (++calls === 1 ? problem(HTTP_STATUS.unavailable) : json(analytics(managedTeam))),
    ]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByText("This team's analytics are temporarily unavailable.")).toBeTruthy());
    expect(charts(container).map((c) => c.getAttribute('state'))).toEqual([
      'unavailable',
      'unavailable',
      'unavailable',
    ]);
    await expectNoSeriousViolations(container);
    await fireEvent.click(await screen.findByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByText('Contributors')).toBeTruthy());
  });

  it("says the caller can't view the team on a 403", async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: ownTeam }));
    page.url = new URL(`http://localhost/manager?team=${otherTeam}`);
    stubRoutes(teamList, [
      '/api/insights/teams/',
      () => problem(HTTP_STATUS.forbidden, { detail: "You can't view this team's analytics." }),
    ]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByText("You can't view this team's analytics.")).toBeTruthy());
    expect(charts(container)).toEqual([]);
  });

  it('shows the withheld note when any figure is withheld', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: ownTeam, managed_team_id: managedTeam }));
    stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(managedTeam, { sleepWithheld: true }))]);
    render(ManagerPage);

    await waitFor(() =>
      expect(
        screen.getByText(
          'Figures from fewer than 3 people are hidden to protect individuals. Totals include only the figures shown.',
        ),
      ).toBeTruthy(),
    );
  });

  it('says when every figure is withheld, with a withheld summary and no charts', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: ownTeam, managed_team_id: managedTeam }));
    stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(managedTeam, { allWithheld: true }))]);
    const { container } = render(ManagerPage);

    await waitFor(() =>
      expect(
        screen.getByText(
          'Not enough contributors in this period yet. Figures appear once at least 3 people have logged.',
        ),
      ).toBeTruthy(),
    );
    expect(screen.getByText('Not enough contributors in this period')).toBeTruthy();
    expect(charts(container)).toEqual([]);
    await expectNoSeriousViolations(container);
  });

  it('keeps the team when a filter changes, re-reading it once', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: ownTeam }));
    page.url = new URL(`http://localhost/manager?team=${managedTeam}`);
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(managedTeam))]);
    render(ManagerPage);
    await waitFor(() => expect(teamUrls(fetch).length).toBe(1));

    await fireEvent.change(await screen.findByLabelText('Activity type'), { target: { value: 'exercise' } });

    await waitFor(() =>
      expect(goto).toHaveBeenLastCalledWith(`/manager?team=${managedTeam}&activityType=exercise`, {
        replace: true,
        reset: false,
      }),
    );
    await waitFor(() => expect(teamUrls(fetch).length).toBe(2));
    expect(teamUrls(fetch)[1]).toContain('activityType=exercise');
  });
});
