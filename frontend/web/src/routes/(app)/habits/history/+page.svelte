<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import {
    ApiProblem,
    GENERIC_ERROR,
    trackingApi,
    type ActivityEntryPage,
    type ActivityType,
    type EntryStatus,
    type Habit,
  } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
  import { localToday } from '#lib/dates.ts';
  import { allOwnHabits } from '#lib/habits.ts';
  import { HABIT_STATUSES, readHistoryFilters, withQuery, writeHistoryFilters, type HistoryFilters } from '#lib/url-filters.ts';

  const PAGE_SIZE = 20;
  const today = localToday();

  let filters = $state<HistoryFilters>(readHistoryFilters(page.url.searchParams, today));
  let entries = $state<ActivityEntryPage | null>(null);
  let loadError = $state<string | null>(null);
  let rangeErrors = $state<string[]>([]);
  // Event Tracking holds no names: they come from the member's own habits, every status (research R13).
  let habits = $state<Habit[]>([]);
  let habitNames = $state(new Map<string, string>());
  let latestRequest = 0;

  const lastPage = $derived(entries ? Math.max(1, Math.ceil(entries.total / entries.pageSize)) : 1);

  onMount(async () => {
    try {
      habits = await allOwnHabits(HABIT_STATUSES);
      habitNames = new Map(habits.map((h) => [h.id, h.name]));
    } catch {
      // The entries still show, with a placeholder for the names.
    }
  });

  $effect(() => {
    const target = withQuery('/habits/history', writeHistoryFilters(filters, today));
    const current = untrack(() => page.url.pathname + page.url.search);
    if (target !== current) {
      void goto(target, { replace: true, reset: false });
    }
    void load($state.snapshot(filters));
  });

  async function load(current: HistoryFilters) {
    const request = ++latestRequest;
    loadError = null;
    rangeErrors = [];
    try {
      const result = await trackingApi.listEntries({
        habitId: current.habit || undefined,
        activityType: current.type,
        status: current.status,
        from: current.from,
        to: current.to,
        page: current.page,
        pageSize: PAGE_SIZE,
      });
      if (request === latestRequest) {
        entries = result;
      }
    } catch (error) {
      if (request !== latestRequest) {
        return;
      }
      entries = null;
      if (error instanceof ApiProblem && error.status === 400) {
        rangeErrors = [...new Set(Object.values(error.fieldErrors).flat())];
      } else {
        loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    }
  }

  function change(changes: Partial<HistoryFilters>) {
    Object.assign(filters, changes, { page: changes.page ?? 1 });
  }
</script>

<svelte:head>
  <title>Activity history · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/habits">Habits</a> / Activity history</p>
<h1>Activity history</h1>

<form class="filters" aria-label="Filter history" onsubmit={(e) => e.preventDefault()}>
  <div class="filter">
    <label for="history-habit">Habit</label>
    <select id="history-habit" value={filters.habit} onchange={(e) => change({ habit: e.currentTarget.value })}>
      <option value="">All habits</option>
      {#each habits as habit (habit.id)}
        <option value={habit.id}>{habit.name}</option>
      {/each}
    </select>
  </div>
  <div class="filter">
    <label for="history-type">Activity type</label>
    <select id="history-type" value={filters.type} onchange={(e) => change({ type: e.currentTarget.value as ActivityType | '' })}>
      <option value="">All types</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
      {/each}
    </select>
  </div>
  <div class="filter">
    <label for="history-status">Status</label>
    <select id="history-status" value={filters.status} onchange={(e) => change({ status: e.currentTarget.value as EntryStatus | '' })}>
      <option value="">Done and missed</option>
      <option value="done">Done</option>
      <option value="missed">Missed</option>
    </select>
  </div>
  <div class="filter">
    <label for="history-from">From</label>
    <input id="history-from" type="date" value={filters.from} onchange={(e) => change({ from: e.currentTarget.value })} />
  </div>
  <div class="filter">
    <label for="history-to">To</label>
    <input id="history-to" type="date" value={filters.to} onchange={(e) => change({ to: e.currentTarget.value })} />
  </div>
</form>

{#if rangeErrors.length > 0}
  <p class="error" role="alert">{rangeErrors.join(' ')}</p>
{:else if loadError}
  <p class="error" role="alert">{loadError}</p>
{:else if !entries}
  <p>Loading…</p>
{:else if entries.items.length === 0}
  <p>No entries match these filters.</p>
{:else}
  <table>
    <thead>
      <tr>
        <th scope="col">Day</th>
        <th scope="col">Habit</th>
        <th scope="col">Activity type</th>
        <th scope="col">Status</th>
      </tr>
    </thead>
    <tbody>
      {#each entries.items as entry (entry.id)}
        <tr>
          <td>{entry.activityDate}</td>
          <td><a href="/habits/{entry.habitId}">{habitNames.get(entry.habitId) ?? 'Habit'}</a></td>
          <td>{activityTypeLabel(entry.activityType)}</td>
          <td><tp-status-badge status={entry.status}></tp-status-badge></td>
        </tr>
      {/each}
    </tbody>
  </table>
  {#if lastPage > 1}
    <nav class="pager" aria-label="History pages">
      <button type="button" disabled={filters.page <= 1} onclick={() => change({ page: filters.page - 1 })}>Previous</button>
      <span>Page {filters.page} of {lastPage} · {entries.total} entries</span>
      <button type="button" disabled={filters.page >= lastPage} onclick={() => change({ page: filters.page + 1 })}>Next</button>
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
    margin: 0 0 var(--tp-space-6);
    font-size: var(--tp-font-size-xl);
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

  table {
    inline-size: 100%;
    border-collapse: collapse;
    background: var(--tp-color-surface-raised);
  }

  th,
  td {
    padding: var(--tp-space-2) var(--tp-space-3);
    border-block-end: 1px solid var(--tp-color-border);
    text-align: start;
  }

  .pager {
    display: flex;
    align-items: center;
    gap: var(--tp-space-4);
    margin-block-start: var(--tp-space-4);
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
