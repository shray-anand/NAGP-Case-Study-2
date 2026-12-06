<!--
  Each activity type's longest run in the period and best streak (specs/006 US1), as the service
  gives them.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { dayCount } from '#lib/messages/challenges.ts';
  import { analyticsMessages as m } from '#lib/messages/analytics.ts';
  import type { StreakListProps } from '../types.ts';

  let { types }: StreakListProps = $props();
</script>

<ul class="streaks" aria-label={m.streaksByType}>
  {#each types as type (type.activityType)}
    <li class="tp-cluster">
      <strong>{activityTypeLabel(type.activityType)}</strong>
      <span>{m.longestRun(dayCount(type.longestRunInRange))}</span>
      <span>{m.bestStreak(dayCount(type.bestStreak))}</span>
    </li>
  {/each}
</ul>

<style>
  .streaks {
    display: grid;
    gap: var(--tp-space-2);
    margin: 0;
    padding: 0;
    list-style: none;
    font-size: var(--tp-font-size-sm);
  }
</style>
