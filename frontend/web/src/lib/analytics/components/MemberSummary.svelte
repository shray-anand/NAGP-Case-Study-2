<!--
  The member's own totals for the period (specs/006 US1): done, missed, the completion rate and the
  habits completed, as the service gives them (FR-028).
-->
<script lang="ts">
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import type { MemberSummaryProps } from '../types.ts';

  let { total }: MemberSummaryProps = $props();

  const rate = $derived(total.completionRate === null ? m.noRate : m.percent(total.completionRate));
</script>

<dl class="tp-cluster summary" aria-label={m.yourSummary}>
  <div>
    <dt>{m.done}</dt>
    <dd class="tp-numeric">{total.done}</dd>
  </div>
  <div>
    <dt>{m.missed}</dt>
    <dd class="tp-numeric">{total.missed}</dd>
  </div>
  <div>
    <dt>{m.completionRate}</dt>
    <dd class="tp-numeric">{rate}</dd>
  </div>
  <div>
    <dt>{m.habitsCompleted}</dt>
    <dd class="tp-numeric">{total.completed}</dd>
  </div>
</dl>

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
</style>
