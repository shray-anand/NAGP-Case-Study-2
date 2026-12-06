<!--
  One challenge in the list (specs/005 FR-025): its name linking to its page, status, "Joined" when
  the member is in it, and its type, dates, target and last day to join.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import type { ChallengeListItemProps } from '../types.ts';
  import ChallengeTag from './ChallengeTag.svelte';

  let { challenge }: ChallengeListItemProps = $props();
</script>

<article class="challenge">
  <div class="tp-cluster">
    <h3><a href="/challenges/{challenge.id}">{challenge.name}</a></h3>
    <ChallengeTag kind={challenge.status} />
    {#if challenge.joined}
      <ChallengeTag kind="joined" />
    {/if}
  </div>
  <dl>
    <dt>{m.activityType}</dt>
    <dd>{activityTypeLabel(challenge.activityType)}</dd>
    <dt>{m.dates}</dt>
    <dd class="tp-numeric">{m.dateRange(challenge.startDate, challenge.endDate)}</dd>
    <dt>{m.target}</dt>
    <dd>{m.dayCount(challenge.target)}</dd>
    <dt>{m.lastDayToJoin}</dt>
    <dd class="tp-numeric">{challenge.lastDayToJoin}</dd>
  </dl>
</article>

<style>
  .challenge {
    display: grid;
    gap: var(--tp-space-2);
    padding-block: var(--tp-space-4);
    border-block-start: var(--tp-size-hairline) solid var(--tp-color-border);
  }

  h3 a {
    color: var(--tp-color-text);
    text-decoration: none;
  }

  h3 a:hover {
    text-decoration: underline;
  }

  dl {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-1) var(--tp-space-4);
    margin: 0;
    font-size: var(--tp-font-size-sm);
  }

  dt {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
  }
</style>
