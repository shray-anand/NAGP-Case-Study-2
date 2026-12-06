<!--
  The team view (FR-008; specs/006 US2): one team's aggregates, never an individual's figures
  (constitution I). Managers see their managed team; administrators choose any team, kept in the URL.
  TeamViewState holds the loads.
-->
<script lang="ts">
  import { onDestroy, onMount, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import AnalyticsFilterControls from '#lib/analytics/components/AnalyticsFilterControls.svelte';
  import TeamCharts from '#lib/analytics/components/TeamCharts.svelte';
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { TeamViewState } from '#lib/pages/team-view-state.svelte.ts';
  import { session } from '#lib/session/session.svelte.ts';

  const view = new TeamViewState(page.url.searchParams, session.role === 'admin', session.managedTeamId);
  onMount(() => void view.loadTeams());
  onDestroy(() => view.dispose());

  // The URL is the source of truth: every change of team or filter is written back, then re-read.
  $effect(() => {
    const target = view.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    untrack(() => view.schedule());
  });
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.teamViewTitle)}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={m.teamViewHeading(view.teamName)} lead={m.teamViewIntro}></tp-page-header>

  {#if view.isAdmin}
    <tp-form-field label={m.team} controlId="manager-team" class="tp-measure">
      <select id="manager-team" value={view.teamId ?? ''} onchange={(e) => view.choose(e.currentTarget.value)}>
        <option value="">{m.chooseTeam}</option>
        {#each view.teams.value ?? [] as option (option.id)}
          <option value={option.id}>{option.name}</option>
        {/each}
      </select>
    </tp-form-field>
  {/if}

  <AnalyticsFilterControls bind:filters={view.filters} today={view.today} idPrefix="manager" />

  {#if !view.teamId}
    <p class="muted">{view.isAdmin ? m.chooseTeamText : m.noManagedTeam}</p>
  {:else if view.forbidden}
    <p class="muted">{m.teamForbidden}</p>
  {:else}
    <TeamCharts {view} />
  {/if}
</div>

<style>
  .muted {
    margin: 0;
    color: var(--tp-color-text-muted);
  }
</style>
