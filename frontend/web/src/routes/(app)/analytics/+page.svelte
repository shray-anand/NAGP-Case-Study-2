<!--
  Own analytics and the team's (FR-008; specs/006 US1, US4): filters in the URL, then "You" and
  "Your team", each loading and failing on its own. AnalyticsState holds the loads; every figure is
  the service's (FR-028), and a team figure from fewer than 3 people is shown as withheld.
-->
<script lang="ts">
  import { onDestroy, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import AnalyticsFilterControls from '#lib/analytics/components/AnalyticsFilterControls.svelte';
  import MemberSummary from '#lib/analytics/components/MemberSummary.svelte';
  import StreakList from '#lib/analytics/components/StreakList.svelte';
  import TeamFigureSummary from '#lib/analytics/components/TeamFigureSummary.svelte';
  import { PERCENT } from '#lib/analytics/constants.ts';
  import { anyWithheld, chartState } from '#lib/analytics/series.ts';
  import AreaRetry from '#lib/core/components/AreaRetry.svelte';
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { AnalyticsState } from '#lib/pages/analytics-state.svelte.ts';
  import { session } from '#lib/session/session.svelte.ts';

  const view = new AnalyticsState(page.url.searchParams, session.teamId);
  onDestroy(() => view.dispose());

  // The URL is the source of truth: every filter change is written back, then both areas re-read.
  $effect(() => {
    const target = view.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    untrack(() => view.schedule());
  });

  const mine = $derived(view.mine.state === 'ready' ? view.mine.value : null);
  const team = $derived(view.team.state === 'ready' ? view.team.value : null);
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.analyticsTitle)}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={m.analyticsTitle} lead={m.analyticsIntro}></tp-page-header>

  <AnalyticsFilterControls bind:filters={view.filters} today={view.today} idPrefix="analytics" />

  <tp-section heading={m.you}>
    <div class="tp-stack">
      {#if view.mine.state === 'unavailable'}
        <AreaRetry text={view.mine.message ?? m.mineUnavailable} onretry={() => void view.loadMine()} />
      {:else if view.mine.state === 'empty'}
        <p>{m.nothingLogged} <a href="/habits">{m.goToHabits}</a></p>
      {/if}
      {#if mine}
        <MemberSummary total={mine.total} />
      {/if}
      {#if view.mine.state !== 'empty'}
        <tp-trend-chart
          caption={m.completionCaption(view.period)}
          series={view.mineCompletion}
          max={PERCENT}
          unit="%"
          state={chartState(view.mine.state)}
        ></tp-trend-chart>
        <tp-trend-chart
          caption={m.doneCaption(view.period)}
          series={view.mineDone}
          kind="bar"
          state={chartState(view.mine.state)}
        ></tp-trend-chart>
        <tp-trend-chart
          caption={m.streaksCaption(view.period)}
          series={view.mineStreaks}
          unit="days"
          state={chartState(view.mine.state)}
        ></tp-trend-chart>
        {#if mine}
          <StreakList types={mine.activityTypes} />
        {/if}
      {/if}
    </div>
  </tp-section>

  <tp-section heading={m.yourTeam}>
    <div class="tp-stack">
      {#if view.teamForbidden}
        <p class="muted">{m.teamForbidden}</p>
      {:else}
        {#if view.team.state === 'unavailable'}
          <AreaRetry text={view.team.message ?? m.teamUnavailable} onretry={() => void view.loadTeam()} />
        {:else if team}
          <TeamFigureSummary figure={team.total} />
          {#if anyWithheld(team)}
            <p class="muted">{m.withheldNote}</p>
          {/if}
        {/if}
        {#if view.teamAllWithheld}
          <p class="muted">{m.allWithheld}</p>
        {:else}
          <tp-trend-chart
            caption={m.teamCompletionCaption(view.period)}
            series={view.teamCompletion}
            max={PERCENT}
            unit="%"
            state={chartState(view.team.state)}
          ></tp-trend-chart>
        {/if}
      {/if}
    </div>
  </tp-section>
</div>

<style>
  .muted {
    margin: 0;
    color: var(--tp-color-text-muted);
  }
</style>
