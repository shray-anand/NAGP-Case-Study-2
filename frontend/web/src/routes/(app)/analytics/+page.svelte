<script lang="ts">
  import { untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { insightApi, type MemberAnalytics, type TeamAnalytics } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS } from '#lib/activity-types.ts';
  import {
    ALL_WITHHELD,
    NOTHING_LOGGED,
    TEAM_FORBIDDEN,
    WITHHELD_NOTE,
    activityTypeColor,
    allWithheld,
    anyWithheld,
    chartState,
    completionSeries,
    doneSeries,
    failureState,
    streakSeries,
    type LoadState,
  } from '#lib/analytics.ts';
  import { dayCount } from '#lib/challenges.ts';
  import { localToday } from '#lib/dates.ts';
  import { session } from '#lib/session.svelte.ts';
  import { readAnalyticsFilters, withQuery, writeAnalyticsFilters, type AnalyticsFilters } from '#lib/url-filters.ts';
  import AnalyticsFilterControls from '#lib/components/AnalyticsFilterControls.svelte';
  import TeamFigureSummary from '#lib/components/TeamFigureSummary.svelte';

  // Own analytics and the team's (specs/006-insights-manager-view US1, US4, contracts/web-routes.md,
  // data-model.md section 14 AppAnalyticsState). The filters live in the URL: read once, written back
  // on every change with no history entry; each change re-reads both areas after a short pause, and
  // a late answer to an older request is dropped. The two areas load and fail independently.
  const RELOAD_DELAY_MS = 250;
  const today = localToday();

  let filters = $state<AnalyticsFilters>(readAnalyticsFilters(page.url.searchParams, today));
  let mine = $state<MemberAnalytics | null>(null);
  let mineState = $state<LoadState>('loading');
  let team = $state<TeamAnalytics | null>(null);
  let teamState = $state<LoadState>('loading');
  let reloadTimer: ReturnType<typeof setTimeout> | undefined;
  let latestMine = 0;
  let latestTeam = 0;
  let firstLoad = true;

  const typeLabel = $derived(filters.activityType ? ACTIVITY_TYPE_LABELS[filters.activityType] : 'All activity types');
  const colorIndex = $derived(filters.activityType ? activityTypeColor(filters.activityType) : 1);
  const mineEmpty = $derived(mine !== null && mine.total.done + mine.total.missed === 0 && mine.total.completed === 0);
  const mineCompletion = $derived(mine ? [completionSeries(mine.days, typeLabel, colorIndex)] : []);
  const mineDone = $derived(mine ? doneSeries(mine.activityTypes) : []);
  const mineStreaks = $derived(mine ? streakSeries(mine.activityTypes) : []);
  const teamCompletion = $derived(team ? [completionSeries(team.days, typeLabel, colorIndex)] : []);
  const teamAllWithheld = $derived(team !== null && allWithheld(team));
  const rangeText = $derived(
    filters.range === 'custom' ? `${filters.from} to ${filters.to}` : `last ${filters.range} days`,
  );

  $effect(() => {
    const current = $state.snapshot(filters) as AnalyticsFilters;
    const target = withQuery('/analytics', writeAnalyticsFilters(current));
    const shown = untrack(() => page.url.pathname + page.url.search);
    if (target !== shown) {
      void goto(target, { replace: true, reset: false });
    }
    clearTimeout(reloadTimer);
    if (untrack(() => firstLoad)) {
      firstLoad = false;
      void loadMine(current);
      void loadTeam(current);
    } else {
      reloadTimer = setTimeout(() => {
        void loadMine(current);
        void loadTeam(current);
      }, RELOAD_DELAY_MS);
    }
    return () => clearTimeout(reloadTimer);
  });

  function query(current: AnalyticsFilters) {
    return { today, from: current.from, to: current.to, activityType: current.activityType };
  }

  async function loadMine(current: AnalyticsFilters) {
    const request = ++latestMine;
    mineState = 'loading';
    try {
      const result = await insightApi.getMine(query(current));
      if (request === latestMine) {
        mine = result;
        mineState = 'ready';
      }
    } catch (error) {
      if (request === latestMine) {
        mineState = failureState(error);
      }
    }
  }

  async function loadTeam(current: AnalyticsFilters) {
    const request = ++latestTeam;
    const teamId = session.teamId;
    if (!teamId) {
      teamState = 'forbidden';
      return;
    }
    teamState = 'loading';
    try {
      const result = await insightApi.getTeam(teamId, query(current));
      if (request === latestTeam) {
        team = result;
        teamState = 'ready';
      }
    } catch (error) {
      if (request === latestTeam) {
        teamState = failureState(error);
      }
    }
  }

  function current(): AnalyticsFilters {
    return $state.snapshot(filters) as AnalyticsFilters;
  }
</script>

<svelte:head>
  <title>Analytics · TeamPulse</title>
</svelte:head>

<h1>Analytics</h1>
<p class="intro">Your own progress, and your team's as a whole. Nobody else sees your figures.</p>

<AnalyticsFilterControls bind:filters {today} idPrefix="analytics" />

<section aria-labelledby="you-heading">
  <h2 id="you-heading">You</h2>
  {#if mineState === 'unavailable'}
    <div class="unavailable" role="status">
      <p>Your analytics are temporarily unavailable.</p>
      <button type="button" onclick={() => void loadMine(current())}>Retry</button>
    </div>
  {:else if mineState === 'ready' && mineEmpty}
    <p class="empty">{NOTHING_LOGGED} <a href="/habits">Go to your habits</a></p>
  {/if}
  {#if mine && mineState === 'ready' && !mineEmpty}
    <dl class="summary" aria-label="Your summary">
      <div><dt>Done</dt><dd>{mine.total.done}</dd></div>
      <div><dt>Missed</dt><dd>{mine.total.missed}</dd></div>
      <div><dt>Completion rate</dt><dd>{mine.total.completionRate === null ? '–' : `${mine.total.completionRate}%`}</dd></div>
      <div><dt>Habits completed</dt><dd>{mine.total.completed}</dd></div>
    </dl>
  {/if}
  {#if !(mineState === 'ready' && mineEmpty)}
    <div class="charts">
      <tp-trend-chart
        caption="Completion rate, {rangeText}"
        series={mineCompletion}
        max={100}
        unit="%"
        state={chartState(mineState)}
      ></tp-trend-chart>
      <tp-trend-chart caption="Done days by activity type, {rangeText}" series={mineDone} kind="bar" state={chartState(mineState)}></tp-trend-chart>
      <tp-trend-chart caption="Streaks by activity type, {rangeText}" series={mineStreaks} unit="days" state={chartState(mineState)}></tp-trend-chart>
    </div>
    {#if mine && mineState === 'ready'}
      <ul class="streaks" aria-label="Streaks by activity type">
        {#each mine.activityTypes as type (type.activityType)}
          <li>
            <strong>{ACTIVITY_TYPE_LABELS[type.activityType]}</strong>
            <span>Longest run in this period: {dayCount(type.longestRunInRange)}</span>
            <span>Best streak: {dayCount(type.bestStreak)}</span>
          </li>
        {/each}
      </ul>
    {/if}
  {/if}
</section>

<section aria-labelledby="team-heading">
  <h2 id="team-heading">Your team</h2>
  {#if teamState === 'forbidden'}
    <p class="muted">{TEAM_FORBIDDEN}</p>
  {:else}
    {#if teamState === 'unavailable'}
      <div class="unavailable" role="status">
        <p>Your team's analytics are temporarily unavailable.</p>
        <button type="button" onclick={() => void loadTeam(current())}>Retry</button>
      </div>
    {:else if team && teamState === 'ready'}
      <TeamFigureSummary figure={team.total} />
      {#if anyWithheld(team)}
        <p class="note">{WITHHELD_NOTE}</p>
      {/if}
    {/if}
    {#if teamState === 'ready' && teamAllWithheld}
      <p class="muted">{ALL_WITHHELD}</p>
    {:else}
      <tp-trend-chart
        caption="Team completion rate, {rangeText}"
        series={teamCompletion}
        max={100}
        unit="%"
        state={chartState(teamState)}
      ></tp-trend-chart>
    {/if}
  {/if}
</section>

<style>
  h1 {
    margin: 0;
    font-size: var(--tp-font-size-xl);
  }

  h2 {
    margin: 0 0 var(--tp-space-3);
    font-size: var(--tp-font-size-lg);
  }

  .intro {
    margin: var(--tp-space-2) 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  section {
    margin-block-end: var(--tp-space-8);
    padding: var(--tp-space-4);
    background: var(--tp-color-surface);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
  }

  a {
    color: var(--tp-color-primary);
  }

  .summary {
    display: flex;
    flex-wrap: wrap;
    gap: var(--tp-space-2) var(--tp-space-6);
    margin: 0 0 var(--tp-space-4);
  }

  .summary div {
    display: grid;
  }

  dt {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
  }

  dd {
    margin: 0;
    font-size: var(--tp-font-size-lg);
    font-weight: var(--tp-font-weight-bold);
  }

  .charts {
    display: grid;
    gap: var(--tp-space-6);
  }

  .streaks {
    display: grid;
    gap: var(--tp-space-2);
    margin: var(--tp-space-4) 0 0;
    padding: 0;
    list-style: none;
    font-size: var(--tp-font-size-sm);
  }

  .streaks li {
    display: flex;
    flex-wrap: wrap;
    gap: var(--tp-space-1) var(--tp-space-4);
  }

  .muted,
  .note {
    color: var(--tp-color-text-muted);
  }

  .note {
    font-size: var(--tp-font-size-sm);
  }

  .unavailable {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--tp-space-3);
    color: var(--tp-color-text-muted);
  }

  button {
    padding: var(--tp-space-1) var(--tp-space-3);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-primary);
    font: inherit;
    cursor: pointer;
  }
</style>
