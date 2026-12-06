// What /analytics and /manager share (specs/006 data-model.md section 14): the URL-driven filters,
// the re-read schedule, and the labels the charts take from the filters.
import { activityTypeLabel } from '#lib/habits/activity-types.ts';
import { localToday } from '#lib/core/dates.ts';
import { ReloadSchedule } from '#lib/core/reload.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { analyticsMessages as m } from '#lib/messages/analytics.ts';
import { readAnalyticsFilters } from './filters.ts';
import { activityTypeColor, describeFailure } from './series.ts';
import type { AnalyticsFilters, TrendColor } from './types.ts';

/** An analytics page's filters and their labels; each page adds its areas and loads. */
export class AnalyticsView {
  readonly today: string;
  filters = $state() as AnalyticsFilters;
  protected readonly reloads = new ReloadSchedule();

  constructor(params: QueryParams, today: string = localToday()) {
    this.today = today;
    this.filters = readAnalyticsFilters(params, today);
  }

  /** "last 30 days", or the custom dates. */
  get period(): string {
    return m.periodText(this.filters.range, this.filters.from, this.filters.to);
  }

  /** The chosen activity type's label, or "All activity types". */
  get typeLabel(): string {
    return this.filters.activityType ? activityTypeLabel(this.filters.activityType) : m.allActivityTypes;
  }

  /** The overall series' colour: the chosen type's, else the first. */
  get colorIndex(): TrendColor {
    return this.filters.activityType ? activityTypeColor(this.filters.activityType) : 1;
  }

  /** The Insight query for the current filters. */
  protected query(): { today: string; from: string; to: string; activityType: AnalyticsFilters['activityType'] } {
    const { from, to, activityType } = $state.snapshot(this.filters);
    return { today: this.today, from, to, activityType };
  }

  /** The text of a failed team read: forbidden on a 403, else `unavailable`. */
  protected teamFailure(unavailable: string): (error: unknown) => string {
    return describeFailure(m.teamForbidden, unavailable);
  }

  /** Drops a re-read still waiting, on leaving the page. */
  dispose(): void {
    this.reloads.dispose();
  }
}
