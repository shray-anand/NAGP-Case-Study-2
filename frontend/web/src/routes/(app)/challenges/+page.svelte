<!--
  The challenge list (FR-008; specs/005 FR-025, contracts/web-routes.md): the filters, written to
  the URL, and each challenge with its status. ChallengeListState holds the loads.
-->
<script lang="ts">
  import { onDestroy, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import ChallengeFilterForm from '#lib/challenges/components/ChallengeFilterForm.svelte';
  import ChallengeListItem from '#lib/challenges/components/ChallengeListItem.svelte';
  import Pager from '#lib/core/components/Pager.svelte';
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { ChallengeListState } from '#lib/pages/challenge-list-state.svelte.ts';

  const list = new ChallengeListState(page.url.searchParams);
  onDestroy(() => list.dispose());

  // The URL is the source of truth: every filter change is written back, then the list re-reads.
  $effect(() => {
    const target = list.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    untrack(() => list.schedule());
  });
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.heading)}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={m.heading} lead={m.intro}>
    <tp-button slot="actions"><a href="/challenges/badges">{m.badges}</a></tp-button>
  </tp-page-header>

  <ChallengeFilterForm {list} />

  {#if !list.rangeInvalid}
    <tp-section
      heading={m.heading}
      state={list.challenges.state}
      loadingText={m.loading}
      unavailableText={list.challenges.message ?? undefined}
      canRetry
      ontpRetry={() => list.load()}
    >
      <ul class="list" aria-label={m.heading}>
        {#each list.challenges.value?.items ?? [] as challenge (challenge.id)}
          <li><ChallengeListItem {challenge} /></li>
        {/each}
      </ul>
      <Pager
        label={m.challengePages}
        page={list.filters.page}
        last={list.lastPage}
        summary={m.pageOf(list.filters.page, list.lastPage, list.challenges.value?.total ?? 0)}
        onturn={(by) => list.change({ page: list.filters.page + by })}
      />
      <tp-empty-state slot="empty" message={m.noMatches}></tp-empty-state>
    </tp-section>
  {/if}
</div>

<style>
  .list {
    margin: 0 0 var(--tp-space-4);
    padding: 0;
    list-style: none;
  }
</style>
