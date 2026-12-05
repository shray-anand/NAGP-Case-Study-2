<script lang="ts">
  import { untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { insightApi, type TeamAnalytics } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS } from '#lib/activity-types.ts';
  import {
    ALL_WITHHELD,
    TEAM_FORBIDDEN,
    WITHHELD_NOTE,
    activityTypeColor,
    allWithheld,
    anyWithheld,
    chartState,
    completionSeries,
    doneSeries,
    failureState,
    type LoadState,
  } from '#lib/analytics.ts';
  import { localToday } from '#lib/dates.ts';
  import { session } from '#lib/session.svelte.ts';
  import { allTeams, type TeamRef } from '#lib/teams.ts';
  import { readAnalyticsFilters, withQuery, writeAnalyticsFilters, type AnalyticsFilters } from '#lib/url-filters.ts';
  import AnalyticsFilterControls from '#lib/components/AnalyticsFilterControls.svelte';
  import TeamFigureSummary from '#lib/components/TeamFigureSummary.svelte';

  // The team view (specs/006-insights-manager-view US2, contracts/web-routes.md, data-model.md
  // section 14). Managers see their managed team; administrators choose any team, kept in the URL as
  // `team`. Every figure is an aggregate the service has already suppressed below 3 contributors:
  // this page draws what it gets and never computes a figure (FR-028).
  const RELOAD_DELAY_MS = 250;
  const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  const today = localToday();
  const isAdmin = session.role === 'admin';

  function initialTeam(): string | null {
    if (!isAdmin) {
      return session.managedTeamId;
    }
    const chosen = page.url.searchParams.get('team') ?? '';
    return UUID.test(chosen) ? chosen : null;
  }

  let filters = $state<AnalyticsFilters>(readAnalyticsFilters(page.url.searchParams, today));
  let teamId = $state<string | null>(initialTeam());
  let teams = $state<TeamRef[]>([]);
  let team = $state<TeamAnalytics | null>(null);
  let teamState = $state<LoadState>('loading');
  let reloadTimer: ReturnType<typeof setTimeout> | undefined;
  let latest = 0;
  let firstLoad = true;

  const teamName = $derived(teams.find((t) => t.id === teamId)?.name ?? null);
  const typeLabel = $derived(filters.activityType ? ACTIVITY_TYPE_LABELS[filters.activityType] : 'All activity types');
  const colorIndex = $derived(filters.activityType ? activityTypeColor(filters.activityType) : 1);
  const overall = $derived(team ? [completionSeries(team.days, typeLabel, colorIndex)] : []);
  const perType = $derived(
    team
      ? team.activityTypes.map((type) => ({
          ...completionSeries(type.days, ACTIVITY_TYPE_LABELS[type.activityType], activityTypeColor(type.activityType)),
          id: type.activityType,
        }))
      : [],
  );
  const done = $derived(team ? doneSeries(team.activityTypes) : []);
  const everythingWithheld = $derived(team !== null && allWithheld(team));
  const rangeText = $derived(filters.range === 'custom' ? `${filters.from} to ${filters.to}` : `last ${filters.range} days`);

  // Team names for the heading and, for administrators, the picker. A failure leaves names out.
  $effect(() => {
    allTeams().then(
      (result) => (teams = result),
      () => (teams = []),
    );
  });

  $effect(() => {
    const current = $state.snapshot(filters) as AnalyticsFilters;
    const chosen = teamId;
    // The team first: it's the page's main choice, then the filters as /analytics writes them.
    const params = new URLSearchParams(isAdmin && chosen ? { team: chosen } : {});
    for (const [key, value] of writeAnalyticsFilters(current)) {
      params.append(key, value);
    }
    const target = withQuery('/manager', params);
    const shown = untrack(() => page.url.pathname + page.url.search);
    if (target !== shown) {
      void goto(target, { replace: true, reset: false });
    }
    clearTimeout(reloadTimer);
    if (!chosen) {
      return;
    }
    if (untrack(() => firstLoad)) {
      firstLoad = false;
      void load(chosen, current);
    } else {
      reloadTimer = setTimeout(() => void load(chosen, current), RELOAD_DELAY_MS);
    }
    return () => clearTimeout(reloadTimer);
  });

  async function load(chosen: string, current: AnalyticsFilters) {
    const request = ++latest;
    teamState = 'loading';
    try {
      const result = await insightApi.getTeam(chosen, { today, from: current.from, to: current.to, activityType: current.activityType });
      if (request === latest) {
        team = result;
        teamState = 'ready';
      }
    } catch (error) {
      if (request === latest) {
        teamState = failureState(error);
      }
    }
  }

  function retry() {
    if (teamId) {
      void load(teamId, $state.snapshot(filters) as AnalyticsFilters);
    }
  }

  function onTeam(value: string) {
    teamId = UUID.test(value) ? value : null;
    team = null;
  }
</script>

<svelte:head>
  <title>Team view · TeamPulse</title>
</svelte:head>

<h1>Team view{teamName ? `: ${teamName}` : ''}</h1>
<p class="intro">Your team's figures as a whole. Individual members' figures are never shown, and any figure from fewer than 3 people is hidden.</p>

{#if isAdmin}
  <div class="picker">
    <label for="manager-team">Team</label>
    <select id="manager-team" value={teamId ?? ''} onchange={(e) => onTeam(e.currentTarget.value)}>
      <option value="">Choose a team</option>
      {#each teams as option (option.id)}
        <option value={option.id}>{option.name}</option>
      {/each}
    </select>
  </div>
{/if}

<AnalyticsFilterControls bind:filters {today} idPrefix="manager" />

{#if !teamId}
  <p class="muted">{isAdmin ? 'Choose a team to see its analytics.' : "You don't manage a team yet."}</p>
{:else if teamState === 'forbidden'}
  <p class="muted">{TEAM_FORBIDDEN}</p>
{:else}
  <section aria-labelledby="team-summary-heading">
    <h2 id="team-summary-heading">Summary, {rangeText}</h2>
    {#if teamState === 'unavailable'}
      <div class="unavailable" role="status">
        <p>This team's analytics are temporarily unavailable.</p>
        <button type="button" onclick={retry}>Retry</button>
      </div>
    {:else if team && teamState === 'ready'}
      <TeamFigureSummary figure={team.total} />
      {#if anyWithheld(team)}
        <p class="note">{WITHHELD_NOTE}</p>
      {/if}
    {/if}
  </section>
  {#if teamState === 'ready' && everythingWithheld}
    <p class="muted">{ALL_WITHHELD}</p>
  {:else}
    <div class="charts">
      <tp-trend-chart caption="Completion rate, {typeLabel.toLowerCase()}, {rangeText}" series={overall} max={100} unit="%" state={chartState(teamState)}></tp-trend-chart>
      <tp-trend-chart caption="Completion rate by activity type, {rangeText}" series={perType} max={100} unit="%" state={chartState(teamState)}></tp-trend-chart>
      <tp-trend-chart caption="Done days by activity type, {rangeText}" series={done} kind="bar" state={chartState(teamState)}></tp-trend-chart>
    </div>
  {/if}
{/if}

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

  .picker {
    display: grid;
    gap: var(--tp-space-1);
    max-inline-size: 24rem;
    margin-block-end: var(--tp-space-4);
  }

  .picker label {
    font-weight: var(--tp-font-weight-bold);
  }

  select {
    padding: var(--tp-space-1) var(--tp-space-2);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
  }

  section {
    margin-block-end: var(--tp-space-6);
    padding: var(--tp-space-4);
    background: var(--tp-color-surface);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
  }

  .charts {
    display: grid;
    gap: var(--tp-space-6);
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
