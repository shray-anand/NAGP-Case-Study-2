<!--
  A team figure as a summary line (specs/006 contracts/web-routes.md): contributors, done, missed and
  the completion rate as the service gives them, or the withheld text. It computes nothing (FR-028).
-->
<script lang="ts">
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import type { TeamFigureSummaryProps } from '../types.ts';

  let { figure }: TeamFigureSummaryProps = $props();
</script>

{#if figure.withheld}
  <p class="withheld">{m.withheldSummary}</p>
{:else}
  <dl class="tp-cluster summary">
    <div>
      <dt>{m.contributors}</dt>
      <dd class="tp-numeric">{figure.contributors}</dd>
    </div>
    <div>
      <dt>{m.done}</dt>
      <dd class="tp-numeric">{figure.done}</dd>
    </div>
    <div>
      <dt>{m.missed}</dt>
      <dd class="tp-numeric">{figure.missed}</dd>
    </div>
    <div>
      <dt>{m.completionRate}</dt>
      <dd class="tp-numeric">{m.percent(figure.completionRate)}</dd>
    </div>
  </dl>
{/if}

<style>
  .summary {
    margin: 0;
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

  .withheld {
    margin: 0;
    color: var(--tp-color-text-muted);
  }
</style>
