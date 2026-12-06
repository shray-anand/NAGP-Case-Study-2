<!--
  The habit list (FR-008, FR-009; specs/003 FR-030): the filters, written to the URL, and each habit
  with its streak and week ribbon. HabitListState holds every load and log; this page composes.
-->
<script lang="ts">
  import { onDestroy, onMount, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { loadState } from '#lib/core/area.svelte.ts';
  import Pager from '#lib/core/components/Pager.svelte';
  import HabitFilterForm from '#lib/habits/components/HabitFilterForm.svelte';
  import HabitWeekCard from '#lib/habits/components/HabitWeekCard.svelte';
  import { commonMessages } from '#lib/messages/common.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { HabitListState } from '#lib/pages/habit-list-state.svelte.ts';

  const list = new HabitListState(page.url.searchParams);
  onMount(() => list.start());
  onDestroy(() => list.dispose());

  // The URL is the source of truth: every filter change is written back, then the list reloads.
  $effect(() => {
    const target = list.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    void list.load();
  });
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.listTitle)}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={m.habitsHeading}>
    <tp-button slot="actions" variant="primary"><a href="/habits/new">{m.newHabit}</a></tp-button>
  </tp-page-header>
  <nav class="tp-cluster" aria-label={m.listTitle}>
    <a href="/habits/team">{m.teamHabits}</a>
    <a href="/habits/history">{m.history}</a>
  </nav>

  <HabitFilterForm {list} label={m.filterHabits} onstatus={(status, checked) => list.setStatus(status, checked)} />

  <tp-section heading={m.listTitle} state={list.habits.state} unavailableText={list.habits.message ?? undefined}>
    <ul class="cards" aria-label={m.listTitle}>
      {#each list.habits.value?.items ?? [] as habit (habit.id)}
        <li>
          <HabitWeekCard
            {habit}
            days={list.ribbon(habit)}
            streak={list.streaks.get(habit.id)}
            streakState={loadState(list.streaks.area.state)}
            logger={list.logger(habit.id)}
            showDescription
          />
        </li>
      {/each}
    </ul>
    <Pager
      label={m.habitPages}
      page={list.filters.page}
      last={list.lastPage}
      summary={m.pageOf(list.filters.page, list.lastPage, list.habits.value?.total ?? 0)}
      onturn={(by) => list.turn(by)}
    />
    <tp-empty-state slot="empty" message={list.filtered ? m.noMatches : m.noHabitsYet}>
      {#if !list.filtered}
        <a slot="action" href="/habits/new">{m.createFirstHabit}</a>
      {/if}
    </tp-empty-state>
  </tp-section>
</div>

<style>
  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(18rem, 1fr));
    gap: var(--tp-space-4);
    margin: 0 0 var(--tp-space-4);
    padding: 0;
    list-style: none;
  }
</style>
