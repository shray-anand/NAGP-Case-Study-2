<!--
  One challenge (FR-008; specs/005 US2, US3, contracts/web-routes.md): its details, joining, the
  member's own progress and the team leaderboard. ChallengeDetailState holds every load and the join.
-->
<script lang="ts">
  import { untrack } from 'svelte';
  import { page } from '$app/state';
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import ChallengeJoin from '#lib/challenges/components/ChallengeJoin.svelte';
  import ChallengeTag from '#lib/challenges/components/ChallengeTag.svelte';
  import { noProgress } from '#lib/challenges/watch.ts';
  import { loadState } from '#lib/core/area.svelte.ts';
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { ChallengeDetailState } from '#lib/pages/challenge-detail-state.svelte.ts';
  import { session } from '#lib/session/session.svelte.ts';

  // A new state per challenge: SvelteKit keeps the page when only the ID changes. The load is
  // untracked, so the state it reads never restarts it.
  const detail = $derived(new ChallengeDetailState(page.params.challengeId ?? ''));
  $effect(() => {
    const current = detail;
    untrack(() => void current.load());
    return () => current.dispose();
  });

  const challenge = $derived(detail.challenge.value);
  const board = $derived(detail.leaderboard.value?.board);
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(challenge ? m.detailTitle(challenge.name) : m.challenge)}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.heading}><a href="/challenges">{m.heading}</a></nav>

  {#if detail.notFound}
    <tp-page-header heading={m.notFoundTitle}></tp-page-header>
    <tp-empty-state message={m.notFound}>
      <a slot="action" href="/challenges">{m.seeAll}</a>
    </tp-empty-state>
  {:else if detail.challenge.state === 'unavailable'}
    <p class="error" role="alert">{detail.challenge.message}</p>
  {:else if !challenge}
    <p class="note">{commonMessages.loading}</p>
  {:else}
    <tp-page-header heading={challenge.name} lead={challenge.description}>
      <span slot="actions"><ChallengeTag kind={challenge.status} /></span>
    </tp-page-header>

    <dl>
      <dt>{m.activityType}</dt>
      <dd>{activityTypeLabel(challenge.activityType)}</dd>
      <dt>{m.dates}</dt>
      <dd class="tp-numeric">{m.dateRange(challenge.startDate, challenge.endDate)}</dd>
      <dt>{m.target}</dt>
      <dd>{m.targetDone(challenge.target)}</dd>
      <dt>{m.lastDayToJoin}</dt>
      <dd class="tp-numeric">{challenge.lastDayToJoin}</dd>
    </dl>

    <ChallengeJoin {detail} />

    <div class="panels">
      {#if challenge.joined}
        <tp-progress-card
          heading={m.yourProgress}
          value={detail.progress.value?.percentComplete ?? 0}
          value-text={m.progressText(detail.progress.value ?? noProgress(challenge.id), challenge.target)}
          detail={detail.progressDetail}
          state={loadState(detail.progress.state)}
        ></tp-progress-card>
      {/if}
      <tp-leaderboard
        rows={detail.leaderboard.value?.rows ?? []}
        own-team-id={session.teamId}
        results={board?.results ?? 'live'}
        final-on={board?.finalOn}
        state={loadState(detail.leaderboard.state)}
      ></tp-leaderboard>
    </div>
  {/if}
</div>

<style>
  dl {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-2) var(--tp-space-6);
    margin: 0;
  }

  dt,
  .note {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
    font-weight: var(--tp-font-weight-medium);
  }

  .panels {
    display: grid;
    gap: var(--tp-space-8);
  }

  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
