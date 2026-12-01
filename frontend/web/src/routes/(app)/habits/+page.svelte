<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import {
    ApiProblem,
    GENERIC_ERROR,
    habitApi,
    type ActivityType,
    type HabitPage,
    type HabitStatus,
    type Streak,
  } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
  import { localToday } from '#lib/dates.ts';
  import { loadStreaks, noStreak } from '#lib/streaks.ts';
  import {
    DEFAULT_HABIT_STATUSES,
    HABIT_STATUSES,
    readHabitFilters,
    withQuery,
    writeHabitFilters,
    type HabitFilters,
  } from '#lib/url-filters.ts';

  const PAGE_SIZE = 20;
  const SEARCH_DELAY_MS = 250;
  const STATUS_LABELS: Record<HabitStatus, string> = { active: 'Active', completed: 'Completed', archived: 'Archived' };

  // The URL is the source of truth (data-model.md section 9): read once, written back on every change.
  let filters = $state<HabitFilters>(readHabitFilters(page.url.searchParams));
  let search = $state(filters.q);
  let habits = $state<HabitPage | null>(null);
  let loadError = $state<string | null>(null);
  let searchTimer: ReturnType<typeof setTimeout> | undefined;
  let latestRequest = 0;

  // Streaks (specs/004-event-pipeline-streaks data-model.md section 11): read once per visit, not
  // per filter change. A failed read marks only the streaks unavailable (FR-025).
  let streaks = $state<Map<string, Streak>>(new Map());
  let streaksState = $state<'loading' | 'ready' | 'unavailable'>('loading');

  onMount(async () => {
    try {
      streaks = await loadStreaks(localToday());
      streaksState = 'ready';
    } catch {
      streaksState = 'unavailable';
    }
  });

  const lastPage = $derived(habits ? Math.max(1, Math.ceil(habits.total / habits.pageSize)) : 1);
  const filtered = $derived(filters.q !== '' || filters.type !== '' || filters.status.join() !== DEFAULT_HABIT_STATUSES.join());

  $effect(() => {
    const target = withQuery('/habits', writeHabitFilters(filters));
    const current = untrack(() => page.url.pathname + page.url.search);
    if (target !== current) {
      void goto(target, { replace: true, reset: false });
    }
    void load($state.snapshot(filters));
  });

  async function load(current: HabitFilters) {
    const request = ++latestRequest;
    loadError = null;
    try {
      const result = await habitApi.listOwnHabits({
        q: current.q,
        activityType: current.type,
        status: current.status,
        page: current.page,
        pageSize: PAGE_SIZE,
      });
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

  function onType(value: string) {
    filters.type = value as ActivityType | '';
    filters.page = 1;
  }

  function onStatus(status: HabitStatus, checked: boolean) {
    const next = HABIT_STATUSES.filter((s) => (s === status ? checked : filters.status.includes(s)));
    filters.status = next.length > 0 ? next : [...DEFAULT_HABIT_STATUSES];
    filters.page = 1;
  }
</script>

<svelte:head>
  <title>Habits · TeamPulse</title>
</svelte:head>

<div class="heading">
  <h1>Your habits</h1>
  <a class="button" href="/habits/new">New habit</a>
</div>
<p class="links"><a href="/habits/team">Team habits</a> · <a href="/habits/history">Activity history</a></p>

<form class="filters" aria-label="Filter habits" onsubmit={(e) => e.preventDefault()}>
  <div class="filter">
    <label for="habit-search">Search</label>
    <input id="habit-search" type="search" maxlength="80" value={search} oninput={(e) => onSearch(e.currentTarget.value)} />
  </div>
  <div class="filter">
    <label for="habit-type">Activity type</label>
    <select id="habit-type" value={filters.type} onchange={(e) => onType(e.currentTarget.value)}>
      <option value="">All types</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
      {/each}
    </select>
  </div>
  <fieldset class="filter">
    <legend>Status</legend>
    {#each HABIT_STATUSES as status (status)}
      <label class="check">
        <input type="checkbox" checked={filters.status.includes(status)} onchange={(e) => onStatus(status, e.currentTarget.checked)} />
        {STATUS_LABELS[status]}
      </label>
    {/each}
  </fieldset>
</form>

{#if loadError}
  <p class="error" role="alert">{loadError}</p>
{:else if !habits}
  <p>Loading…</p>
{:else if habits.items.length === 0}
  {#if filtered}
    <p>No habits match these filters.</p>
  {:else}
    <p>You have no habits yet. <a href="/habits/new">Create your first habit</a>.</p>
  {/if}
{:else}
  <ul class="cards" aria-label="Habits">
    {#each habits.items as habit (habit.id)}
      {@const streak = streaks.get(habit.id) ?? noStreak(habit.id)}
      <li>
        <tp-habit-card
          heading={habit.name}
          activity-type={activityTypeLabel(habit.activityType)}
          visibility={habit.visibility}
          status={habit.status}
          href="/habits/{habit.id}"
        >
          <tp-streak slot="streak" state={streaksState} current={streak.currentStreak} longest={streak.longestStreak}></tp-streak>
          {#if habit.description}
            <span slot="description">{habit.description}</span>
          {/if}
        </tp-habit-card>
      </li>
    {/each}
  </ul>
  {#if lastPage > 1}
    <nav class="pager" aria-label="Habit pages">
      <button type="button" class="secondary" disabled={filters.page <= 1} onclick={() => (filters.page -= 1)}>Previous</button>
      <span>Page {filters.page} of {lastPage} · {habits.total} habits</span>
      <button type="button" class="secondary" disabled={filters.page >= lastPage} onclick={() => (filters.page += 1)}>Next</button>
    </nav>
  {/if}
{/if}

<style>
  .heading {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: var(--tp-space-4);
  }

  h1 {
    margin: 0;
    font-size: var(--tp-font-size-xl);
  }

  .links {
    margin: var(--tp-space-2) 0 var(--tp-space-6);
  }

  a {
    color: var(--tp-color-primary);
  }

  .button {
    padding: var(--tp-space-2) var(--tp-space-4);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    text-decoration: none;
    font-weight: var(--tp-font-weight-bold);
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
    margin: 0;
    padding: 0;
    border: 0;
  }

  .filter > label,
  legend {
    padding: 0;
    font-weight: var(--tp-font-weight-bold);
  }

  .check {
    display: inline-flex;
    align-items: center;
    gap: var(--tp-space-1);
    margin-inline-end: var(--tp-space-3);
  }

  input[type='search'],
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
