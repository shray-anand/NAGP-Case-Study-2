// Responses to tp-trend-chart props (specs/006-insights-manager-view contracts/web-routes.md "Helpers",
// data-model.md section 14). These copy figures and never compute one (FR-028): the Insight service
// counts, rates and suppresses. A withheld team figure becomes a withheld point; a null completion
// rate (no entries) becomes a gap.
import type { ActivityType, MemberActivityType, MemberDayFigure, TeamActivityType, TeamAnalytics, TeamDayFigure } from './api/client.ts';
import { ACTIVITY_TYPES, ACTIVITY_TYPE_LABELS } from './activity-types.ts';

/** The texts of contracts/web-routes.md "Withheld data" and "States on each page". */
export const WITHHELD_NOTE = 'Figures from fewer than 3 people are hidden to protect individuals. Totals include only the figures shown.';
export const WITHHELD_SUMMARY = 'Not enough contributors in this period';
export const ALL_WITHHELD = 'Not enough contributors in this period yet. Figures appear once at least 3 people have logged.';
export const TEAM_FORBIDDEN = "You can't view this team's analytics.";
export const NOTHING_LOGGED = 'Nothing logged in this period yet.';

/** The state of one area of an analytics page (data-model.md section 14). */
export type LoadState = 'loading' | 'ready' | 'unavailable' | 'forbidden';

/**
 * The state a failed read leaves an area in: 403 is forbidden, anything else (503, network)
 * unavailable. Reads `status` from the client's ApiProblem without importing the client.
 */
export function failureState(error: unknown): 'unavailable' | 'forbidden' {
  return typeof error === 'object' && error !== null && (error as { status?: unknown }).status === 403 ? 'forbidden' : 'unavailable';
}

/** The chart state for an area's load state; a ready area with nothing to show is `empty`. */
export function chartState(state: LoadState, empty = false): 'ready' | 'loading' | 'empty' | 'unavailable' {
  if (state === 'loading') return 'loading';
  if (state === 'ready') return empty ? 'empty' : 'ready';
  return 'unavailable';
}

/** One point of a chart series (the library's `TrendSeries` point). */
export interface TrendPoint {
  date: string;
  value: number | null;
  withheld?: boolean;
}

/** One chart series (contracts/ui-components.md `TrendSeries`). */
export interface TrendSeries {
  id: string;
  label: string;
  colorIndex: 1 | 2 | 3 | 4 | 5;
  points: TrendPoint[];
}

type DayFigure = MemberDayFigure | TeamDayFigure;

/** The chart colour of an activity type: its place in the canonical order, so a type has one colour everywhere. */
export function activityTypeColor(type: ActivityType): 1 | 2 | 3 | 4 | 5 {
  return (ACTIVITY_TYPES.indexOf(type) + 1) as 1 | 2 | 3 | 4 | 5;
}

function isWithheld(figure: DayFigure): boolean {
  return 'withheld' in figure && figure.withheld;
}

/** A completion-rate series from day figures: each day's rate, a gap with no entries, a withheld point when hidden. */
export function completionSeries(days: readonly DayFigure[], label: string, colorIndex: 1 | 2 | 3 | 4 | 5): TrendSeries {
  return {
    id: 'completion',
    label,
    colorIndex,
    points: days.map((day) => (isWithheld(day) ? { date: day.date, value: null, withheld: true } : { date: day.date, value: day.completionRate })),
  };
}

/** One series per type of the done count per day. */
export function doneSeries(types: readonly (MemberActivityType | TeamActivityType)[]): TrendSeries[] {
  return types.map((type) => ({
    id: type.activityType,
    label: ACTIVITY_TYPE_LABELS[type.activityType],
    colorIndex: activityTypeColor(type.activityType),
    points: type.days.map((day: DayFigure) =>
      isWithheld(day) ? { date: day.date, value: null, withheld: true } : { date: day.date, value: day.done },
    ),
  }));
}

/** One series per type of the streak on each day. */
export function streakSeries(types: readonly MemberActivityType[]): TrendSeries[] {
  return types.map((type) => ({
    id: type.activityType,
    label: ACTIVITY_TYPE_LABELS[type.activityType],
    colorIndex: activityTypeColor(type.activityType),
    points: type.streakTrend.map((point) => ({ date: point.date, value: point.streak })),
  }));
}

/** Whether any figure the team view shows is withheld: the summary, a day, a type's total or one bucket. */
export function anyWithheld(team: TeamAnalytics): boolean {
  return (
    team.total.withheld ||
    team.days.some((day) => day.withheld) ||
    team.activityTypes.some((type) => type.total.withheld || type.days.some((day) => day.withheld))
  );
}

/** Whether every figure is withheld: nothing to show yet. */
export function allWithheld(team: TeamAnalytics): boolean {
  return team.total.withheld;
}
