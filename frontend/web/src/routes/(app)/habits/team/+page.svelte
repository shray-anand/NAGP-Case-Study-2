<script lang="ts">
  import { untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { ApiProblem, GENERIC_ERROR, habitApi, type ActivityType, type TeamHabitPage } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
  import { readTeamHabitFilters, withQuery, writeTeamHabitFilters, type TeamHabitFilters } from '#lib/url-filters.ts';

  const PAGE_SIZE = 20;
  const SEARCH_DELAY_MS = 250;

  let filters = $state<TeamHabitFilters>(readTeamHabitFilters(page.url.searchParams));
  let search = $state(filters.q);
  let habits = $state<TeamHabitPage | null>(null);
  let loadError = $state<string | null>(null);
  let searchTimer: ReturnType<typeof setTimeout> | undefined;
  let latestRequest = 0;

  const lastPage = $derived(habits ? Math.max(1, Math.ceil(habits.total / habits.pageSize)) : 1);

  $effect(() => {
    const target = withQuery('/habits/team', writeTeamHabitFilters(filters));
    const current = untrack(() => page.url.pathname + page.url.search);
    if (target !== current) {
      void goto(target, { replace: true, reset: false });
    }
    void load($state.snapshot(filters));
  });

  async function load(current: TeamHabitFilters) {
    const request = ++latestRequest;
    loadError = null;
    try {
      const result = await habitApi.listTeamHabits({ q: current.q, activityType: current.type, page: current.page, pageSize: PAGE_SIZE });
      if (request === latestRequest) {
        habits = result;
      }
    } catch (error) {
      if (request === latestRequest) {
        loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    }
  }

  function onSearch(value: string) {
    search = value;
    clearTimeout(searchTimer);
    searchTimer = setTimeout(() => {
      filters.q = value.trim();
      filters.page = 1;
    }, SEARCH_DELAY_MS);
  }
</script>

<svelte:head>
  <title>Team habits · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/habits">Habits</a> / Team habits</p>
<h1>Team habits</h1>
<p class="intro">
  Habits your teammates share with the team. You see the habit, never anyone's daily entries.
</p>

<form class="filters" aria-label="Filter team habits" onsubmit={(e) => e.preventDefault()}>
  <div class="filter">
    <label for="team-search">Search</label>
    <input id="team-search" type="search" maxlength="80" value={search} oninput={(e) => onSearch(e.currentTarget.value)} />
  </div>
  <div class="filter">
    <label for="team-type">Activity type</label>
    <select
      id="team-type"
      value={filters.type}
      onchange={(e) => {
        filters.type = e.currentTarget.value as ActivityType | '';
        filters.page = 1;
      }}
    >
      <option value="">All types</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
      {/each}
    </select>
  </div>
</form>

{#if loadError}
  <p class="error" role="alert">{loadError}</p>
{:else if !habits}
  <p>Loading…</p>
{:else if habits.items.length === 0}
  {#if filters.q || filters.type}
    <p>No team habits match these filters.</p>
  {:else}
    <p>Your teammates haven't shared any habits with the team yet.</p>
  {/if}
{:else}
  <ul class="cards" aria-label="Team habits">
    {#each habits.items as habit (habit.id)}
      <li>
        <tp-habit-card heading={habit.name} activity-type={activityTypeLabel(habit.activityType)} visibility="team-shared" status={habit.status}>
          {#if habit.description}
            <span slot="description">{habit.description}</span>
          {/if}
        </tp-habit-card>
      </li>
    {/each}
  </ul>
  {#if lastPage > 1}
    <nav class="pager" aria-label="Team habit pages">
      <button type="button" disabled={filters.page <= 1} onclick={() => (filters.page -= 1)}>Previous</button>
      <span>Page {filters.page} of {lastPage} · {habits.total} habits</span>
      <button type="button" disabled={filters.page >= lastPage} onclick={() => (filters.page += 1)}>Next</button>
    </nav>
  {/if}
{/if}

<style>
  .crumbs {
    margin: 0 0 var(--tp-space-2);
    color: var(--tp-color-text-muted);
  }

  a {
    color: var(--tp-color-primary);
  }

  h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .intro {
    margin: 0 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  .filters {
    display: flex;
    flex-wrap: wrap;
    gap: var(--tp-space-4);
    margin-block-end: var(--tp-space-6);
  }

  .filter {
    display: grid;
    gap: var(--tp-space-1);
  }

  .filter label {
    font-weight: var(--tp-font-weight-bold);
  }

  input,
  select {
    padding: var(--tp-space-1) var(--tp-space-2);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
  }

  .cards {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(18rem, 1fr));
    gap: var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .pager {
    display: flex;
    align-items: center;
    gap: var(--tp-space-4);
    margin-block-start: var(--tp-space-6);
  }

  button {
    padding: var(--tp-space-1) var(--tp-space-3);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-primary);
    font: inherit;
    cursor: pointer;
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
