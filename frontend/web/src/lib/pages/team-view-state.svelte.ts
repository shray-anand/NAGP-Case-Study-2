// /manager (specs/006 US2, data-model.md section 14): one team's aggregates. A manager sees their
// managed team; an administrator picks any team, kept in the URL as `team`. Every figure is one the
// service has already suppressed below 3 contributors: no individual figure exists here
// (constitution I), and nothing is computed (FR-028).
import { insightApi } from '#lib/api/insight.ts';
import type { TeamAnalytics } from '#lib/api/types.ts';
import { UUID } from '#lib/analytics/constants.ts';
import { writeTeamViewFilters } from '#lib/analytics/filters.ts';
import { allWithheld, completionByType, completionSeries, doneSeries } from '#lib/analytics/series.ts';
import type { TrendSeries } from '#lib/analytics/types.ts';
import { AnalyticsView } from '#lib/analytics/view.svelte.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { withQuery } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { analyticsMessages as m } from '#lib/messages/analytics.ts';
import { identityApi } from '#lib/api/identity.ts';
import type { TeamRef } from '#lib/api/types.ts';

/** The team view's team, filters and figures. */
export class TeamViewState extends AnalyticsView {
  readonly isAdmin: boolean;
  teamId = $state<string | null>(null);
  readonly teams = new Area<TeamRef[]>();
  readonly team = new Area<TeamAnalytics>();

  /** `managedTeamId` is the manager's team; an administrator's comes from the URL. */
  constructor(params: QueryParams, isAdmin: boolean, managedTeamId: string | null, today?: string) {
    super(params, today);
    this.isAdmin = isAdmin;
    this.teamId = isAdmin ? this.#chosen(params.get('team')) : managedTeamId;
  }

  /** The page's URL: an administrator's team, then the filters. */
  get url(): string {
    return withQuery('/manager', writeTeamViewFilters(this.isAdmin ? this.teamId : null, this.filters));
  }

  /** The chosen team's name, once the names are read. */
  get teamName(): string | null {
    return (this.teams.value ?? []).find((team) => team.id === this.teamId)?.name ?? null;
  }

  /** The overall completion rate, one series. */
  get overall(): TrendSeries[] {
    return this.team.value ? [completionSeries(this.team.value.days, this.typeLabel, this.colorIndex)] : [];
  }

  /** The completion rate per activity type. */
  get perType(): TrendSeries[] {
    return this.team.value ? completionByType(this.team.value.activityTypes) : [];
  }

  /** The done days per activity type. */
  get done(): TrendSeries[] {
    return this.team.value ? doneSeries(this.team.value.activityTypes) : [];
  }

  /** Whether the read was refused: the page shows only the forbidden text. */
  get forbidden(): boolean {
    return this.team.state === 'unavailable' && this.team.message === m.teamForbidden;
  }

  /** Whether every figure is withheld: no charts, only the withheld texts. */
  get everythingWithheld(): boolean {
    return this.team.state === 'ready' && this.team.value !== null && allWithheld(this.team.value);
  }

  /** Reads the team names, for the heading and the picker; a failure leaves names out. */
  loadTeams(): Promise<void> {
    return this.teams.run(() => identityApi.allTeams().catch(() => []));
  }

  /** Reads the chosen team's figures: at once the first time, then after a pause; nothing with no team. */
  schedule(): void {
    if (this.teamId) {
      this.reloads.schedule(() => void this.load());
    } else {
      this.reloads.dispose();
    }
  }

  /** Reads the chosen team's figures now; only the latest read is kept. */
  load(): Promise<void> {
    const teamId = this.teamId;
    if (!teamId) {
      return Promise.resolve();
    }
    const query = this.query();
    return this.team.run(
      () => insightApi.getTeam(teamId, query),
      undefined,
      this.teamFailure(m.managedTeamUnavailable),
    );
  }

  /** The administrator picks a team, or none. */
  choose(value: string): void {
    this.teamId = this.#chosen(value);
  }

  /** `value` when it's a team ID, else no team. */
  #chosen(value: string | null): string | null {
    return value && UUID.test(value) ? value : null;
  }
}
