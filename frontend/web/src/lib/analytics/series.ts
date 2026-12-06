// Responses to tp-trend-chart props (specs/006-insights-manager-view contracts/web-routes.md
// "Helpers", data-model.md section 14). These copy figures and never compute one (FR-028): the
// Insight service counts, rates and suppresses. A withheld team figure becomes a withheld point; a
// null completion rate (no entries) becomes a gap.
import { activityTypeLabel } from '#lib/habits/activity-types.ts';
import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
import type { ActivityType, MemberActivityType, TeamActivityType, TeamAnalytics } from '#lib/api/types.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import type { AreaState, DescribeError } from '#lib/core/types.ts';
import type { DayFigure, FailureKind, TrendChartState, TrendColor, TrendPoint, TrendSeries } from './types.ts';

/**
 * How a failed read ends: 403 is forbidden, anything else (503, network) unavailable. Reads `status`
 * from the client's ApiProblem without importing the client.
 */
export function failureState(error: unknown): FailureKind {
  const status = typeof error === 'object' && error !== null ? (error as { status?: unknown }).status : undefined;
  return status === HTTP_STATUS.forbidden ? 'forbidden' : 'unavailable';
}

/** A DescribeError for an analytics area: the forbidden text for a 403, else the unavailable text. */
export function describeFailure(forbidden: string, unavailable: string): DescribeError {
  return (error) => (failureState(error) === 'forbidden' ? forbidden : unavailable);
}

/** The chart state for an area's state; a ready area with nothing to show is `empty`. */
export function chartState(state: AreaState, empty = false): TrendChartState {
  return state === 'ready' && empty ? 'empty' : state;
}

/** The chart colour of an activity type: its place in the canonical order, so a type has one colour everywhere. */
export function activityTypeColor(type: ActivityType): TrendColor {
  return (ACTIVITY_TYPES.indexOf(type) + 1) as TrendColor;
}

/** Whether the service withheld a day's figure. */
function isWithheld(figure: DayFigure): boolean {
  return 'withheld' in figure && figure.withheld;
}

/** A day's point: the figure `pick` reads, or a withheld point. */
function pointOf(day: DayFigure, pick: (day: DayFigure) => number | null): TrendPoint {
  return isWithheld(day) ? { date: day.date, value: null, withheld: true } : { date: day.date, value: pick(day) };
}

/** A completion-rate series from day figures: each day's rate, a gap with no entries, a withheld point when hidden. */
export function completionSeries(days: readonly DayFigure[], label: string, colorIndex: TrendColor): TrendSeries {
  return { id: 'completion', label, colorIndex, points: days.map((day) => pointOf(day, (d) => d.completionRate)) };
}

/** One completion-rate series per activity type, each in its type's colour. */
export function completionByType(types: readonly TeamActivityType[]): TrendSeries[] {
  return types.map((type) => ({
    ...completionSeries(type.days, activityTypeLabel(type.activityType), activityTypeColor(type.activityType)),
    id: type.activityType,
  }));
}

/** One series per type of the done count per day. */
export function doneSeries(types: readonly (MemberActivityType | TeamActivityType)[]): TrendSeries[] {
  return types.map((type) => ({
    id: type.activityType,
    label: activityTypeLabel(type.activityType),
    colorIndex: activityTypeColor(type.activityType),
    points: type.days.map((day: DayFigure) => pointOf(day, (d) => d.done)),
  }));
}

/** One series per type of the streak on each day. */
export function streakSeries(types: readonly MemberActivityType[]): TrendSeries[] {
  return types.map((type) => ({
    id: type.activityType,
    label: activityTypeLabel(type.activityType),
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
