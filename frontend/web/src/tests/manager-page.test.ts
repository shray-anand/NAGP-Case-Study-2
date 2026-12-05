// The team view: which team, the administrator's picker, the states and the withheld texts
// (specs/006-insights-manager-view US2, contracts/web-routes.md, data-model.md section 14).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/manager'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import ManagerPage from '../routes/(app)/manager/+page.svelte';
import { addDays, localToday } from '#lib/dates.ts';
import { session } from '#lib/session.svelte.ts';
import { deferred, json, pageOf, problem, sessionResponse, stubRoutes, type Route } from './support';

const today = localToday();
const OWN = '0193f1a0-0000-7000-8000-0000000000a1';
const MANAGED = '0193f1a0-0000-7000-8000-0000000000a2';
const OTHER = '0193f1a0-0000-7000-8000-0000000000a3';
const TEAMS = [
  { id: OWN, name: 'Platform' },
  { id: MANAGED, name: 'North' },
  { id: OTHER, name: 'South' },
];

type Chart = HTMLElement & { series: Array<{ id: string; points: Array<{ date: string; value: number | null; withheld?: boolean }> }> };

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

const WITHHELD = { withheld: true, contributors: null, done: null, missed: null, completionRate: null };
const SHOWN = { withheld: false, contributors: 3, done: 2, missed: 1, completionRate: 67 };

function analytics(teamId: string, options: { allWithheld?: boolean; sleepWithheld?: boolean } = {}) {
  const from = addDays(today, -29);
  const dates = Array.from({ length: 30 }, (_, i) => addDays(from, i));
  const figure = options.allWithheld ? WITHHELD : SHOWN;
  return {
    teamId,
    from,
    to: today,
    activityType: null,
    minimumGroupSize: 3,
    total: figure,
    days: dates.map((date) => ({ date, ...figure })),
    activityTypes: ['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition'].map((activityType) => {
      const typeFigure = options.allWithheld || (options.sleepWithheld && activityType === 'sleep') || activityType !== 'exercise' ? WITHHELD : SHOWN;
      return { activityType, total: typeFigure, days: dates.map((date) => ({ date, ...typeFigure })) };
    }),
  };
}

const teamUrls = (fetch: ReturnType<typeof stubRoutes>) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith('/api/insights/teams/'));
const charts = (container: HTMLElement) => [...container.querySelectorAll('tp-trend-chart')] as Chart[];
const teamList: Route = ['/api/identity/teams', () => pageOf(TEAMS, TEAMS.length, 1, 100)];

describe('team view', () => {
  beforeEach(() => {
    session.signOut();
    goto.mockReset();
    page.url = new URL('http://localhost/manager');
  });

  afterEach(() => vi.unstubAllGlobals());

  it('shows a manager their managed team, by name, with its summary and three charts', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: OWN, managed_team_id: MANAGED }));
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', (url) => json(analytics(url.includes(MANAGED) ? MANAGED : OWN))]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByRole('heading', { level: 1 }).textContent).toBe('Team view: North'));
    expect(teamUrls(fetch)).toEqual([`/api/insights/teams/${MANAGED}?today=${today}&from=${addDays(today, -29)}&to=${today}`]);
    await waitFor(() => expect(screen.getByText('Contributors')).toBeTruthy());
    const [overall, perType, done] = charts(container);
    expect(overall!.series[0]!.points[0]).toEqual({ date: addDays(today, -29), value: 67 });
    expect(perType!.series.map((s) => s.id)).toEqual(['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition']);
    expect(perType!.series[2]!.points[0]).toEqual({ date: addDays(today, -29), value: null, withheld: true });
    expect(done!.getAttribute('kind')).toBe('bar');
    expect(screen.queryByLabelText('Team')).toBeNull();
  });

  it('asks an administrator without a team parameter to choose one, and writes the choice to the URL', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: OWN }));
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(OTHER))]);
    render(ManagerPage);

    await waitFor(() => expect(screen.getByRole('option', { name: 'South' })).toBeTruthy());
    expect(screen.getByText('Choose a team to see its analytics.')).toBeTruthy();
    const picker = screen.getByLabelText('Team') as HTMLSelectElement;
    expect([...picker.options].map((o) => o.textContent)).toEqual(['Choose a team', 'Platform', 'North', 'South']);
    expect(teamUrls(fetch)).toEqual([]);

    await fireEvent.change(screen.getByLabelText('Team'), { target: { value: OTHER } });

    await waitFor(() => expect(goto).toHaveBeenLastCalledWith(`/manager?team=${OTHER}`, { replace: true, reset: false }));
    await waitFor(() => expect(teamUrls(fetch).length).toBe(1));
    expect(teamUrls(fetch)[0]).toContain(`/api/insights/teams/${OTHER}?`);
  });

  it('reads the team named in the URL for an administrator', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: OWN }));
    page.url = new URL(`http://localhost/manager?team=${MANAGED}&range=7`);
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(MANAGED))]);
    render(ManagerPage);

    await waitFor(() => expect(teamUrls(fetch).length).toBe(1));
    expect(teamUrls(fetch)[0]).toBe(`/api/insights/teams/${MANAGED}?today=${today}&from=${addDays(today, -6)}&to=${today}`);
    expect(goto).not.toHaveBeenCalled();
  });

  it('draws the charts as loading, then ready', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: OWN, managed_team_id: MANAGED }));
    const slow = deferred<Response>();
    stubRoutes(teamList, ['/api/insights/teams/', () => slow.promise as unknown as Response]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(charts(container).length).toBe(3));
    expect(charts(container).map((c) => c.getAttribute('state'))).toEqual(['loading', 'loading', 'loading']);
    slow.resolve(json(analytics(MANAGED)));
    await waitFor(() => expect(charts(container)[0]!.getAttribute('state')).toBe('ready'));
  });

  it('marks the charts unavailable on a 503 and retries', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: OWN, managed_team_id: MANAGED }));
    let calls = 0;
    stubRoutes(teamList, ['/api/insights/teams/', () => (++calls === 1 ? problem(503) : json(analytics(MANAGED)))]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByText("This team's analytics are temporarily unavailable.")).toBeTruthy());
    expect(charts(container).map((c) => c.getAttribute('state'))).toEqual(['unavailable', 'unavailable', 'unavailable']);
    await fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByText('Contributors')).toBeTruthy());
  });

  it('says the caller can\'t view the team on a 403', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: OWN }));
    page.url = new URL(`http://localhost/manager?team=${OTHER}`);
    stubRoutes(teamList, ['/api/insights/teams/', () => problem(403, { detail: "You can't view this team's analytics." })]);
    const { container } = render(ManagerPage);

    await waitFor(() => expect(screen.getByText("You can't view this team's analytics.")).toBeTruthy());
    expect(charts(container)).toEqual([]);
  });

  it('shows the withheld note when any figure is withheld', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: OWN, managed_team_id: MANAGED }));
    stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(MANAGED, { sleepWithheld: true }))]);
    render(ManagerPage);

    await waitFor(() =>
      expect(screen.getByText('Figures from fewer than 3 people are hidden to protect individuals. Totals include only the figures shown.')).toBeTruthy(),
    );
  });

  it('says when every figure is withheld, with a withheld summary and no charts', async () => {
    session.signIn(sessionResponse({ role: 'manager', team_id: OWN, managed_team_id: MANAGED }));
    stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(MANAGED, { allWithheld: true }))]);
    const { container } = render(ManagerPage);

    await waitFor(() =>
      expect(screen.getByText('Not enough contributors in this period yet. Figures appear once at least 3 people have logged.')).toBeTruthy(),
    );
    expect(screen.getByText('Not enough contributors in this period')).toBeTruthy();
    expect(charts(container)).toEqual([]);
  });

  it('keeps the team when a filter changes, re-reading it once', async () => {
    session.signIn(sessionResponse({ role: 'admin', team_id: OWN }));
    page.url = new URL(`http://localhost/manager?team=${MANAGED}`);
    const fetch = stubRoutes(teamList, ['/api/insights/teams/', () => json(analytics(MANAGED))]);
    render(ManagerPage);
    await waitFor(() => expect(teamUrls(fetch).length).toBe(1));

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'exercise' } });

    await waitFor(() => expect(goto).toHaveBeenLastCalledWith(`/manager?team=${MANAGED}&activityType=exercise`, { replace: true, reset: false }));
    await waitFor(() => expect(teamUrls(fetch).length).toBe(2));
    expect(teamUrls(fetch)[1]).toContain('activityType=exercise');
  });
});
