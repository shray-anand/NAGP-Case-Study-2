<!--
  Joining a challenge (specs/005 US2): the button, the outcome once the service confirms it, with
  this page's one motion moment, why it can't be joined, and a link to a habit that would count.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import type { ChallengeJoinProps } from '../types.ts';

  let { detail }: ChallengeJoinProps = $props();
  const challenge = $derived(detail.challenge.value);
</script>

{#if challenge}
  <section class="tp-stack join" aria-label={m.takingPartLabel}>
    {#if challenge.joined}
      <p class="joined" role="status">{m.takingPart}</p>
    {:else if challenge.canJoin}
      <div>
        <tp-button variant="primary">
          <button type="button" onclick={() => detail.join()} disabled={detail.joining}>
            {detail.joining ? m.joining : m.join}
          </button>
        </tp-button>
      </div>
      {#if detail.joinMessage}
        <p class="error" role="alert">{detail.joinMessage}</p>
      {/if}
    {:else}
      <p class="closed">{detail.joinMessage ?? m.joinClosed}</p>
    {/if}
    {#if detail.hasHabitOfType === false}
      <p class="hint">
        {m.noHabitHint}
        <a href="/habits/new?activityType={challenge.activityType}">
          {m.createHabitOf(activityTypeLabel(challenge.activityType))}
        </a>
      </p>
    {/if}
  </section>
{/if}

<style>
  .join {
    --tp-stack-gap: var(--tp-space-3);
  }

  /* The one motion moment: the confirmation settles in. Reduced motion zeroes the duration. */
  .joined {
    padding-inline-start: var(--tp-space-3);
    border-inline-start: var(--tp-space-1) solid var(--tp-color-success);
    font-weight: var(--tp-font-weight-medium);
    animation: joined-in var(--tp-motion-duration-medium) var(--tp-motion-easing);
  }

  @keyframes joined-in {
    from {
      opacity: 0;
      transform: translateY(var(--tp-space-2));
    }
  }

  .closed,
  .hint {
    color: var(--tp-color-text-muted);
  }

  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
