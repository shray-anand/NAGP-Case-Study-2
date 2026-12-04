<script lang="ts">
  // A team figure as a summary line (specs/006-insights-manager-view contracts/web-routes.md):
  // contributors, done, missed and the completion rate as the service gives them, or the withheld text.
  import type { TeamFigure } from '#lib/api/client.ts';
  import { WITHHELD_SUMMARY } from '#lib/analytics.ts';

  let { figure }: { figure: TeamFigure } = $props();
</script>

{#if figure.withheld}
  <p class="summary withheld">{WITHHELD_SUMMARY}</p>
{:else}
  <dl class="summary">
    <div><dt>Contributors</dt><dd>{figure.contributors}</dd></div>
    <div><dt>Done</dt><dd>{figure.done}</dd></div>
    <div><dt>Missed</dt><dd>{figure.missed}</dd></div>
    <div><dt>Completion rate</dt><dd>{figure.completionRate}%</dd></div>
  </dl>
{/if}

<style>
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

  .withheld {
    color: var(--tp-color-text-muted);
  }
</style>
