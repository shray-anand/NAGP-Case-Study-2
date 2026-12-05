// Responses to chart series (specs/006-insights-manager-view contracts/web-routes.md "Helpers", FR-028):
// figures are copied, never computed; a withheld figure is a withheld point, a null rate a gap.
import { describe, expect, it } from 'vitest';
import type { MemberActivityType, TeamAnalytics } from '#lib/api/client.ts';
import {
  activityTypeColor,
  allWithheld,
  anyWithheld,
  chartState,
  completionSeries,
  doneSeries,
  failureState,
  streakSeries,
} from '#lib/analytics.ts';

const shown = (date: string, done: number, missed: number, completionRate: number) =>
  ({ date, withheld: false, contributors: 3, done, missed, completionRate }) as const;
const withheld = (date: string) => ({ date, withheld: true, contributors: null, done: null, missed: null, completionRate: null }) as const;
const WITHHELD_FIGURE = { withheld: true, contributors: null, done: null, missed: null, completionRate: null } as const;

function memberType(overrides: Partial<MemberActivityType> = {}): MemberActivityType {
  return {
    activityType: 'exercise',
    total: { done: 2, missed: 1, completionRate: 67, completed: 0 },
    days: [
      { date: '2026-12-01', done: 1, missed: 0, completionRate: 100, completed: 0 },
      { date: '2026-12-02', done: 0, missed: 0, completionRate: null, completed: 0 },
      { date: '2026-12-03', done: 1, missed: 1, completionRate: 50, completed: 0 },
    ],
    streakTrend: [
      { date: '2026-12-01', streak: 4 },
      { date: '2026-12-02', streak: 0 },
      { date: '2026-12-03', streak: 1 },
    ],
    longestRunInRange: 4,
    bestStreak: 6,
    ...overrides,
  };
}

function team(overrides: Partial<TeamAnalytics> = {}): TeamAnalytics {
  return {
    teamId: 'team-1',
    from: '2026-12-02',
    to: '2026-12-03',
    activityType: null,
    minimumGroupSize: 3,
    total: { withheld: false, contributors: 3, done: 2, missed: 1, completionRate: 67 },
    days: [shown('2026-12-02', 2, 1, 67), shown('2026-12-03', 2, 1, 67)],
    activityTypes: [
      {
        activityType: 'exercise',
        total: { withheld: false, contributors: 3, done: 2, missed: 1, completionRate: 67 },
        days: [shown('2026-12-02', 2, 1, 67), shown('2026-12-03', 2, 1, 67)],
      },
    ],
    ...overrides,
  };
}

describe('analytics mappings', () => {
  it('gives each type its place in the canonical order as its colour', () => {
    expect((['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition'] as const).map(activityTypeColor)).toEqual([1, 2, 3, 4, 5]);
  });

  it('copies member completion rates, a null rate becoming a gap', () => {
    expect(completionSeries(memberType().days, 'Exercise', 1)).toEqual({
      id: 'completion',
      label: 'Exercise',
      colorIndex: 1,
      points: [
        { date: '2026-12-01', value: 100 },
        { date: '2026-12-02', value: null },
        { date: '2026-12-03', value: 50 },
      ],
    });
  });

  it('turns a withheld team figure into a withheld point', () => {
    expect(completionSeries([shown('2026-12-02', 3, 0, 100), withheld('2026-12-03')], 'All activity types', 1).points).toEqual([
      { date: '2026-12-02', value: 100 },
      { date: '2026-12-03', value: null, withheld: true },
    ]);
  });

  it('copies done counts per type, with the type label and colour', () => {
    const series = doneSeries([memberType(), memberType({ activityType: 'sleep' })]);
    expect(series.map((s) => [s.id, s.label, s.colorIndex])).toEqual([
      ['exercise', 'Exercise', 1],
      ['sleep', 'Sleep', 3],
    ]);
    expect(series[0]!.points.map((p) => p.value)).toEqual([1, 0, 1]);
    const teamDone = doneSeries([{ activityType: 'hydration', total: WITHHELD_FIGURE, days: [withheld('2026-12-03'), shown('2026-12-04', 5, 1, 83)] }]);
    expect(teamDone[0]!.points).toEqual([
      { date: '2026-12-03', value: null, withheld: true },
      { date: '2026-12-04', value: 5 },
    ]);
  });

  it('copies the streak on each day', () => {
    expect(streakSeries([memberType()])[0]!.points.map((p) => p.value)).toEqual([4, 0, 1]);
  });

  it('says when any figure or every figure is withheld', () => {
    expect(anyWithheld(team())).toBe(false);
    expect(anyWithheld(team({ days: [withheld('2026-12-02'), shown('2026-12-03', 2, 1, 67)] }))).toBe(true);
    expect(anyWithheld(team({ activityTypes: [{ activityType: 'sleep', total: WITHHELD_FIGURE, days: [] }] }))).toBe(true);
    expect(allWithheld(team())).toBe(false);
    expect(allWithheld(team({ total: WITHHELD_FIGURE }))).toBe(true);
  });

  it('maps a 403 to forbidden and anything else to unavailable, and load states to chart states', () => {
    expect(failureState({ status: 403 })).toBe('forbidden');
    expect(failureState({ status: 503 })).toBe('unavailable');
    expect(failureState(new TypeError('network'))).toBe('unavailable');
    expect([chartState('loading'), chartState('ready'), chartState('ready', true), chartState('unavailable')]).toEqual([
      'loading',
      'ready',
      'empty',
      'unavailable',
    ]);
  });
});
