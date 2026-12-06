<!--
  The team's shared habits (FR-008; specs/003 US5, FR-030): read-only cards with no link and no
  logging, filtered by search and activity type in the URL. TeamHabitsState holds the loads.
-->
<script lang="ts">
  import { onDestroy, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import Pager from '#lib/core/components/Pager.svelte';
  import HabitFilterForm from '#lib/habits/components/HabitFilterForm.svelte';
  import { commonMessages } from '#lib/messages/common.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { TeamHabitsState } from '#lib/pages/team-habits-state.svelte.ts';

  const team = new TeamHabitsState(page.url.searchParams);
  onDestroy(() => team.dispose());

  // The URL is the source of truth: every filter change is written back, then the list reloads.
  $effect(() => {
    const target = team.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    void team.load();
  });
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.teamHabitsTitle)}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.listTitle}><a href="/habits">{m.listTitle}</a></nav>
  <tp-page-header heading={m.teamHabitsTitle} lead={m.teamIntro}></tp-page-header>

  <HabitFilterForm list={team} label={m.filterTeamHabits} />

  <tp-section heading={m.teamHabitsTitle} state={team.habits.state} unavailableText={team.habits.message ?? undefined}>
    <ul class="cards" aria-label={m.teamHabitsTitle}>
      {#each team.habits.value?.items ?? [] as habit (habit.id)}
        <li>
          <tp-habit-card
            heading={habit.name}
            activity-type={activityTypeLabel(habit.activityType)}
            visibility="team-shared"
            status={habit.status}
          >
            {#if habit.description}
              <span slot="description">{habit.description}</span>
            {/if}
          </tp-habit-card>
        </li>
      {/each}
    </ul>
    <Pager
      label={m.teamHabitPages}
      page={team.filters.page}
      last={team.lastPage}
      summary={m.pageOf(team.filters.page, team.lastPage, team.habits.value?.total ?? 0)}
      onturn={(by) => team.turn(by)}
    />
    <tp-empty-state slot="empty" message={team.filtered ? m.noTeamMatches : m.noTeamHabits}></tp-empty-state>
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
