<script lang="ts">
  import { onMount } from 'svelte';
  import { challengeApi, type Badge } from '#lib/api/client.ts';

  // The member's badge collection (specs/005-challenges-leaderboards-badges US4, FR-024,
  // data-model.md section 18): every badge, earned first, each group in catalog order. Only the
  // caller's own badges: the service reads them by the token's sub.
  let badges = $state<Badge[]>([]);
  let badgesState = $state<'loading' | 'ready' | 'unavailable'>('loading');

  const earned = $derived(badges.filter((badge) => badge.earnedOn !== null));
  const ordered = $derived([...earned, ...badges.filter((badge) => badge.earnedOn === null)]);

  onMount(async () => {
    try {
      badges = (await challengeApi.getBadges()).badges;
      badgesState = 'ready';
    } catch {
      badgesState = 'unavailable';
    }
  });
</script>

<svelte:head>
  <title>Badges · Challenges · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/challenges">Challenges</a> / Badges</p>
<h1>Your badges</h1>

{#if badgesState === 'loading'}
  <p>Loading badges…</p>
{:else if badgesState === 'unavailable'}
  <p class="muted">Badges temporarily unavailable</p>
{:else}
  <p class="summary">You have earned {earned.length} of {badges.length} badges. Badges are yours alone: nobody else can see them.</p>
  <ul class="badges" aria-label="Badges">
    {#each ordered as badge (badge.badgeId)}
      <li>
        <tp-badge name={badge.name} description={badge.description} earned-on={badge.earnedOn ?? undefined}></tp-badge>
      </li>
    {/each}
  </ul>
{/if}

<style>
  .crumbs {
    margin: 0 0 var(--tp-space-2);
    color: var(--tp-color-text-muted);
  }

  .crumbs a {
    color: var(--tp-color-primary);
  }

  h1 {
    margin: 0 0 var(--tp-space-4);
    font-size: var(--tp-font-size-xl);
  }

  .summary,
  .muted {
    color: var(--tp-color-text-muted);
  }

  .badges {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
    gap: var(--tp-space-4);
    margin: var(--tp-space-6) 0 0;
    padding: 0;
    list-style: none;
  }
</style>
