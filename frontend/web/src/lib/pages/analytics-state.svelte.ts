// /analytics (specs/006 US1, US4, data-model.md section 14 AppAnalyticsState): the member's own
// figures and their team's, two areas that load and fail independently. Every figure is copied from
// the service, never computed (FR-028); a 403 on the team shows the forbidden text.
import { insightApi } from '#lib/api/insight.ts';
import type { MemberAnalytics, TeamAnalytics } from '#lib/api/types.ts';
import { writeAnalyticsFilters } from '#lib/analytics/filters.ts';
import { allWithheld, completionSeries, doneSeries, streakSeries } from '#lib/analytics/series.ts';
import type { TrendSeries } from '#lib/analytics/types.ts';
import { AnalyticsView } from '#lib/analytics/view.svelte.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { withQuery } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { analyticsMessages as m } from '#lib/messages/analytics.ts';

/** The analytics page's filters and its two areas. */
export class AnalyticsState extends AnalyticsView {
  readonly mine = new Area<MemberAnalytics>();
  readonly team = new Area<TeamAnalytics>();
  readonly #teamId: string | null;

  constructor(params: QueryParams, teamId: string | null, today?: string) {
    super(params, today);
    this.#teamId = teamId;
  }

  /** The page's URL for the current filters. */
  get url(): string {
    return withQuery('/analytics', writeAnalyticsFilters(this.filters));
  }

  /** Own completion rate, one series. */
  get mineCompletion(): TrendSeries[] {
    return this.mine.value ? [completionSeries(this.mine.value.days, this.typeLabel, this.colorIndex)] : [];
  }

  /** Own done days, one series per type. */
  get mineDone(): TrendSeries[] {
    return this.mine.value ? doneSeries(this.mine.value.activityTypes) : [];
  }

  /** Own streaks, one series per type. */
  get mineStreaks(): TrendSeries[] {
    return this.mine.value ? streakSeries(this.mine.value.activityTypes) : [];
  }

  /** The team's completion rate, one series. */
  get teamCompletion(): TrendSeries[] {
    return this.team.value ? [completionSeries(this.team.value.days, this.typeLabel, this.colorIndex)] : [];
  }

  /** Whether the team read was refused: the area shows only the forbidden text. */
  get teamForbidden(): boolean {
    return this.team.state === 'unavailable' && this.team.message === m.teamForbidden;
  }

  /** Whether every team figure is withheld. */
  get teamAllWithheld(): boolean {
    return this.team.state === 'ready' && this.team.value !== null && allWithheld(this.team.value);
  }

  /** Reads both areas: at once the first time, then after a pause. */
  schedule(): void {
    this.reloads.schedule(() => {
      void this.loadMine();
      void this.loadTeam();
    });
  }

  /** Reads own figures; nothing logged and no habit completed is the empty state. */
  loadMine(): Promise<void> {
    const query = this.query();
    return this.mine.run(
      () => insightApi.getMine(query),
      (mine) => mine.total.done + mine.total.missed === 0 && mine.total.completed === 0,
      () => m.mineUnavailable,
    );
  }

  /** Reads the team's figures; a member with no team can't view any. */
  loadTeam(): Promise<void> {
    const query = this.query();
    const teamId = this.#teamId;
    const describe = this.teamFailure(m.teamUnavailable);
    if (!teamId) {
      return this.team.run(
        () => Promise.reject(new Error('no team')),
        undefined,
        () => m.teamForbidden,
      );
    }
    return this.team.run(() => insightApi.getTeam(teamId, query), undefined, describe);
  }
}
