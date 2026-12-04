// The analytics page: own analytics and the team's, the URL-mirrored filters, the 250 ms re-read,
// late answers and each area's states (specs/006-insights-manager-view US1, US4, contracts/web-routes.md,
// data-model.md section 14 AppAnalyticsState, SC-008).
import { fireEvent, render, screen, waitFor } from '@testing-library/svelte';
import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';

const { goto, page } = vi.hoisted(() => ({
  goto: vi.fn(),
  page: { url: new URL('http://localhost/analytics'), params: {} as Record<string, string> },
}));
vi.mock('$app/navigation', () => ({ goto }));
vi.mock('$app/state', () => ({ page }));

import AnalyticsPage from '../routes/(app)/analytics/+page.svelte';
import { addDays, localToday } from '#lib/dates.ts';
import { session } from '#lib/session.svelte.ts';
import { deferred, json, problem, sessionResponse, stubRoutes, type Route } from './support';

const today = localToday();
const TEAM = '0193f1a0-0000-7000-8000-0000000000aa';

type Chart = HTMLElement & { series: Array<{ id: string; points: Array<{ date: string; value: number | null; withheld?: boolean }> }> };

// A stand-in for the library element, so the page's property binding (series) can be read. Svelte sets a
// property only when the element's prototype has a setter for it, as Stencil's elements do.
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

const days = (from: string, to: string) => {
  const list: string[] = [];
  for (let d = from; d <= to; d = addDays(d, 1)) list.push(d);
  return list;
};

function mine(options: { from?: string; to?: string; done?: number; missed?: number; activityType?: string | null } = {}) {
  const from = options.from ?? addDays(today, -29);
  const to = options.to ?? today;
  const done = options.done ?? 2;
  const missed = options.missed ?? 1;
  const rate = done + missed === 0 ? null : Math.round((100 * done) / (done + missed));
  const dayFigures = days(from, to).map((date, i) =>
    i === 0 ? { date, done, missed, completionRate: rate, completed: 1 } : { date, done: 0, missed: 0, completionRate: null, completed: 0 },
  );
  const types = (options.activityType ? [options.activityType] : ['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition']).map((type, i) => ({
    activityType: type,
    total: i === 0 ? { done, missed, completionRate: rate, completed: 1 } : { done: 0, missed: 0, completionRate: null, completed: 0 },
    days: dayFigures.map((d) => (i === 0 ? d : { ...d, done: 0, missed: 0, completionRate: null, completed: 0 })),
    streakTrend: dayFigures.map((d) => ({ date: d.date, streak: i === 0 ? 3 : 0 })),
    longestRunInRange: i === 0 ? 3 : 0,
    bestStreak: i === 0 ? 7 : 0,
  }));
  return {
    from,
    to,
    activityType: options.activityType ?? null,
    total: { done, missed, completionRate: rate, completed: done + missed === 0 ? 0 : 1 },
    days: dayFigures,
    activityTypes: types,
  };
}

const WITHHELD = { withheld: true, contributors: null, done: null, missed: null, completionRate: null };
const SHOWN = { withheld: false, contributors: 4, done: 6, missed: 2, completionRate: 75 };

function team(options: { allWithheld?: boolean; someWithheld?: boolean } = {}) {
  const from = addDays(today, -29);
  const dayFigures = days(from, today).map((date, i) =>
    options.allWithheld || (options.someWithheld && i > 0) ? { date, ...WITHHELD } : { date, ...SHOWN },
  );
  return {
    teamId: TEAM,
    from,
    to: today,
    activityType: null,
    minimumGroupSize: 3,
    total: options.allWithheld ? WITHHELD : SHOWN,
    days: dayFigures,
    activityTypes: [],
  };
}

const MINE = '/api/insights/me?';
const TEAM_PATH = `/api/insights/teams/${TEAM}?`;
const urls = (fetch: ReturnType<typeof stubRoutes>, prefix: string) =>
  fetch.mock.calls.map(([url]) => String(url)).filter((url) => url.startsWith(prefix));
const charts = (container: HTMLElement) => [...container.querySelectorAll('tp-trend-chart')] as Chart[];
const routes = (mineResponse: (url: string) => Response, teamResponse: (url: string) => Response = () => json(team())): Route[] => [
  [MINE, mineResponse],
  [TEAM_PATH, teamResponse],
];

describe('analytics page', () => {
  beforeEach(() => {
    session.signOut();
    session.signIn(sessionResponse({ team_id: TEAM }));
    goto.mockReset();
    page.url = new URL('http://localhost/analytics');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

  it('reads the last 30 days for the caller and the caller\'s team, without touching the URL', async () => {
    const fetch = stubRoutes(...routes(() => json(mine())));

    render(AnalyticsPage);

    await waitFor(() => expect(urls(fetch, MINE).length).toBe(1));
    expect(urls(fetch, MINE)[0]).toBe(`/api/insights/me?today=${today}&from=${addDays(today, -29)}&to=${today}`);
    expect(urls(fetch, TEAM_PATH)[0]).toBe(`/api/insights/teams/${TEAM}?today=${today}&from=${addDays(today, -29)}&to=${today}`);
    expect((screen.getByLabelText('Period') as HTMLSelectElement).value).toBe('30');
    expect(goto).not.toHaveBeenCalled();
  });

  it('shows the summary, three charts drawn from the response, and each type\'s streaks', async () => {
    stubRoutes(...routes(() => json(mine())));
    const { container } = render(AnalyticsPage);

    await waitFor(() => expect(screen.getByLabelText('Your summary')).toBeTruthy());
    const summary = screen.getByLabelText('Your summary').textContent ?? '';
    expect(summary).toContain('Done2');
    expect(summary).toContain('Missed1');
    expect(summary).toContain('Completion rate67%');
    expect(summary).toContain('Habits completed1');
    const [completion, done, streaks] = charts(container);
    expect(completion!.getAttribute('state')).toBe('ready');
    expect(completion!.series[0]!.points[0]).toEqual({ date: addDays(today, -29), value: 67 });
    expect(completion!.series[0]!.points[1]).toEqual({ date: addDays(today, -28), value: null });
    expect(done!.series.map((s) => s.id)).toEqual(['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition']);
    expect(streaks!.series[0]!.points[0]!.value).toBe(3);
    expect(screen.getByText('Longest run in this period: 3 days')).toBeTruthy();
    expect(screen.getByText('Best streak: 7 days')).toBeTruthy();
  });

  it('draws every chart as loading until the answer arrives', async () => {
    const slow = deferred<Response>();
    stubRoutes(...routes(() => slow.promise as unknown as Response));
    const { container } = render(AnalyticsPage);

    await waitFor(() => expect(charts(container).length).toBeGreaterThan(0));
    expect(charts(container).slice(0, 3).map((c) => c.getAttribute('state'))).toEqual(['loading', 'loading', 'loading']);
    slow.resolve(json(mine()));
    await waitFor(() => expect(charts(container)[0]!.getAttribute('state')).toBe('ready'));
  });

  it('says when nothing was logged, with a link to the habits', async () => {
    stubRoutes(...routes(() => json(mine({ done: 0, missed: 0 }))));
    render(AnalyticsPage);

    await waitFor(() => expect(screen.getByText(/Nothing logged in this period yet\./)).toBeTruthy());
    expect(screen.getByRole('link', { name: 'Go to your habits' }).getAttribute('href')).toBe('/habits');
  });

  it('marks own charts unavailable on a 503, keeps the team area, and retries', async () => {
    let calls = 0;
    const fetch = stubRoutes(...routes(() => (++calls === 1 ? problem(503) : json(mine()))));
    const { container } = render(AnalyticsPage);

    await waitFor(() => expect(screen.getByText('Your analytics are temporarily unavailable.')).toBeTruthy());
    expect(charts(container)[0]!.getAttribute('state')).toBe('unavailable');
    await waitFor(() => expect(charts(container).at(-1)!.getAttribute('state')).toBe('ready'));

    await fireEvent.click(screen.getByRole('button', { name: 'Retry' }));
    await waitFor(() => expect(screen.getByLabelText('Your summary')).toBeTruthy());
    expect(urls(fetch, MINE).length).toBe(2);
  });

  it('re-reads once after 250 ms on a filter change, and writes the URL with replace', async () => {
    const fetch = stubRoutes(...routes(() => json(mine())));
    render(AnalyticsPage);
    await waitFor(() => expect(urls(fetch, MINE).length).toBe(1));
    vi.useFakeTimers();

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });
    await fireEvent.change(screen.getByLabelText('Period'), { target: { value: '7' } });
    expect(goto).toHaveBeenLastCalledWith('/analytics?activityType=sleep&range=7', { replace: true, reset: false });
    await vi.advanceTimersByTimeAsync(249);
    expect(urls(fetch, MINE).length).toBe(1);
    await vi.advanceTimersByTimeAsync(1);
    vi.useRealTimers();

    await waitFor(() => expect(urls(fetch, MINE).length).toBe(2));
    expect(urls(fetch, MINE)[1]).toBe(`/api/insights/me?today=${today}&from=${addDays(today, -6)}&to=${today}&activityType=sleep`);
    expect(urls(fetch, TEAM_PATH).length).toBe(2);
  });

  it('restores a custom range from the URL and keeps the dates within 90 days', async () => {
    const from = addDays(today, -20);
    page.url = new URL(`http://localhost/analytics?range=custom&from=${from}&to=${today}`);
    const fetch = stubRoutes(...routes(() => json(mine({ from }))));
    render(AnalyticsPage);

    await waitFor(() => expect(urls(fetch, MINE)[0]).toContain(`from=${from}&to=${today}`));
    const fromInput = screen.getByLabelText('From') as HTMLInputElement;
    expect(fromInput.min).toBe(addDays(today, -365));
    expect(fromInput.max).toBe(today);

    await fireEvent.change(fromInput, { target: { value: addDays(today, -200) } });
    await waitFor(() =>
      expect(goto).toHaveBeenLastCalledWith(`/analytics?range=custom&from=${addDays(today, -200)}&to=${addDays(today, -111)}`, { replace: true, reset: false }),
    );
  });

  it('drops a late answer to an older request', async () => {
    const slow = deferred<Response>();
    let calls = 0;
    stubRoutes(...routes(() => (++calls === 1 ? (slow.promise as unknown as Response) : json(mine({ done: 5, missed: 0, activityType: 'sleep' })))));
    render(AnalyticsPage);
    await waitFor(() => expect(calls).toBe(1));

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });
    await waitFor(() => expect(screen.getByLabelText('Your summary').textContent).toContain('Done5'));
    slow.resolve(json(mine({ done: 9, missed: 9 })));
    await new Promise((resolve) => setTimeout(resolve, 20));

    expect(screen.getByLabelText('Your summary').textContent).toContain('Done5');
  });

  it('follows a filter change within 1 s when the service answers at once (SC-008)', async () => {
    stubRoutes(...routes((url) => json(mine({ activityType: url.includes('activityType=sleep') ? 'sleep' : null }))));
    const { container } = render(AnalyticsPage);
    await waitFor(() => expect(charts(container)[1]!.series.length).toBe(5));
    const started = performance.now();

    await fireEvent.change(screen.getByLabelText('Activity type'), { target: { value: 'sleep' } });

    await waitFor(() => expect(charts(container)[1]!.series.map((s) => s.id)).toEqual(['sleep']), { timeout: 1000 });
    expect(performance.now() - started).toBeLessThan(1000);
  });

  describe('your team', () => {
    it('shows the team summary and its chart, with withheld days as withheld points and the note', async () => {
      stubRoutes(...routes(() => json(mine()), () => json(team({ someWithheld: true }))));
      const { container } = render(AnalyticsPage);

      await waitFor(() => expect(screen.getByText('Contributors')).toBeTruthy());
      expect(screen.getByText(/Figures from fewer than 3 people are hidden to protect individuals\./)).toBeTruthy();
      const teamChart = charts(container).at(-1)!;
      expect(teamChart.series[0]!.points[0]).toEqual({ date: addDays(today, -29), value: 75 });
      expect(teamChart.series[0]!.points[1]).toEqual({ date: addDays(today, -28), value: null, withheld: true });
    });

    it('says so when every figure is withheld', async () => {
      stubRoutes(...routes(() => json(mine()), () => json(team({ allWithheld: true }))));
      render(AnalyticsPage);

      await waitFor(() => expect(screen.getByText(/Not enough contributors in this period yet\./)).toBeTruthy());
      expect(screen.getByText('Not enough contributors in this period')).toBeTruthy();
    });

    it('says the caller can\'t view the team on a 403', async () => {
      stubRoutes(...routes(() => json(mine()), () => problem(403, { detail: "You can't view this team's analytics." })));
      render(AnalyticsPage);

      await waitFor(() => expect(screen.getByText("You can't view this team's analytics.")).toBeTruthy());
      expect(screen.getByLabelText('Your summary')).toBeTruthy();
    });

    it('marks the team chart unavailable on a 503 while own analytics still show', async () => {
      stubRoutes(...routes(() => json(mine()), () => problem(503)));
      const { container } = render(AnalyticsPage);

      await waitFor(() => expect(screen.getByText("Your team's analytics are temporarily unavailable.")).toBeTruthy());
      expect(charts(container).at(-1)!.getAttribute('state')).toBe('unavailable');
      expect(screen.getByLabelText('Your summary')).toBeTruthy();
    });
  });
});
