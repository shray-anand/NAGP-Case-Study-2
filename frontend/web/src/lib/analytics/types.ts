// The analytics pages' types (specs/006-insights-manager-view data-model.md section 14).
import type { TeamViewState } from '#lib/pages/team-view-state.svelte.ts';
import type {
  ActivityType,
  MemberActivityType,
  MemberDayFigure,
  MemberFigure,
  TeamDayFigure,
  TeamFigure,
} from '#lib/api/types.ts';

export type { TrendChartState, TrendPoint, TrendSeries } from '@teampulse/ui-components/types/tp-trend-chart/types';

/** A period preset in days, or two chosen dates. */
export type AnalyticsRange = '7' | '30' | '90' | 'custom';

/** A period preset in days. */
export type PresetRange = Exclude<AnalyticsRange, 'custom'>;

/** The first and last day of a period, both counted, as `YYYY-MM-DD`. */
export interface DateRange {
  from: string;
  to: string;
}

/** `/analytics` and `/manager`: the type and the range, with `from` and `to` always resolved. */
export interface AnalyticsFilters extends DateRange {
  activityType?: ActivityType;
  range: AnalyticsRange;
}

/** A chart colour: `--tp-color-trend-<n>`, one per activity type. */
export type TrendColor = 1 | 2 | 3 | 4 | 5;

/** One day's figures, a member's or the team's. */
export type DayFigure = MemberDayFigure | TeamDayFigure;

/** Why an analytics read failed: the caller may not see it, or the service didn't answer. */
export type FailureKind = 'unavailable' | 'forbidden';

/** AnalyticsFilterForm's properties. */
export interface AnalyticsFilterFormProps {
  /** The filters, bound: the form writes every change back. */
  filters: AnalyticsFilters;
  /** The device's local date, `YYYY-MM-DD`. */
  today: string;
  /** Prefixes the control IDs, so two forms on one page stay distinct. */
  idPrefix: string;
}

/** TeamFigureSummary's properties. */
export interface TeamFigureSummaryProps {
  figure: TeamFigure;
}

/** MemberSummary's properties: the member's totals for the period. */
export interface MemberSummaryProps {
  total: MemberFigure;
}

/** StreakList's properties: the member's figures per activity type. */
export interface StreakListProps {
  types: readonly MemberActivityType[];
}

/** TeamCharts' properties: the team view's state. */
export interface TeamChartsProps {
  view: TeamViewState;
}
