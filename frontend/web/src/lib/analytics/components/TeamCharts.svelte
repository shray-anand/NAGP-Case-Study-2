<!--
  The team view's figures (specs/006 US2): the summary with the withheld note, then three charts, or
  only the withheld texts when every figure is withheld. Every figure is the service's (FR-028).
-->
<script lang="ts">
  import AreaRetry from '#lib/core/components/AreaRetry.svelte';
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import { PERCENT } from '../constants.ts';
  import { anyWithheld, chartState } from '../series.ts';
  import type { TeamChartsProps } from '../types.ts';
  import TeamFigureSummary from './TeamFigureSummary.svelte';

  let { view }: TeamChartsProps = $props();

  const team = $derived(view.team.state === 'ready' ? view.team.value : null);
  const state = $derived(chartState(view.team.state));
</script>

<tp-section heading={m.summaryHeading(view.period)}>
  <div class="tp-stack">
    {#if view.team.state === 'unavailable'}
      <AreaRetry text={view.team.message ?? m.managedTeamUnavailable} onretry={() => void view.load()} />
    {:else if team}
      <TeamFigureSummary figure={team.total} />
      {#if anyWithheld(team)}
        <p class="muted">{m.withheldNote}</p>
      {/if}
    {/if}
  </div>
</tp-section>
{#if view.everythingWithheld}
  <p class="muted">{m.allWithheld}</p>
{:else}
  <tp-trend-chart
    caption={m.typeCompletionCaption(view.typeLabel, view.period)}
    series={view.overall}
    max={PERCENT}
    unit="%"
    {state}
  ></tp-trend-chart>
  <tp-trend-chart caption={m.byTypeCaption(view.period)} series={view.perType} max={PERCENT} unit="%" {state}
  ></tp-trend-chart>
  <tp-trend-chart caption={m.doneCaption(view.period)} series={view.done} kind="bar" {state}></tp-trend-chart>
{/if}

<style>
  .muted {
    margin: 0;
    color: var(--tp-color-text-muted);
  }
</style>
