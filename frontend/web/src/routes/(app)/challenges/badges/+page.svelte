<!--
  The member's badge collection (FR-008; specs/005 US4, FR-024): every badge, earned first, with
  how many are earned. Badges are private to the member. BadgesState holds the load.
-->
<script lang="ts">
  import { onMount } from 'svelte';
  import { commonMessages } from '#lib/messages/common.ts';
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import { BadgesState } from '#lib/pages/badges-state.svelte.ts';

  const collection = new BadgesState();
  onMount(() => void collection.load());
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.badgesPageTitle)}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.heading}><a href="/challenges">{m.heading}</a></nav>
  <tp-page-header heading={m.badgesTitle} lead={m.badgesPrivate}></tp-page-header>

  <tp-section
    heading={m.badges}
    state={collection.badges.state}
    loadingText={m.badgesLoading}
    unavailableText={collection.badges.message ?? undefined}
    canRetry
    ontpRetry={() => void collection.load()}
  >
    <p class="summary">{m.badgesEarned(collection.earned.length, collection.ordered.length)}</p>
    <ul class="badges" aria-label={m.badges}>
      {#each collection.ordered as badge (badge.badgeId)}
        <li>
          <tp-badge name={badge.name} description={badge.description} earned-on={badge.earnedOn ?? undefined}
          ></tp-badge>
        </li>
      {/each}
    </ul>
    <tp-empty-state slot="empty" message={m.noBadges}></tp-empty-state>
  </tp-section>
</div>

<style>
  .summary {
    margin: 0 0 var(--tp-space-4);
    color: var(--tp-color-text-muted);
  }

  .badges {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr));
    gap: var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }
</style>
