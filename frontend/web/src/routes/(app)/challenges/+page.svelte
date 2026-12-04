<script lang="ts">
  import { untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { ApiProblem, GENERIC_ERROR, challengeApi, type ActivityType, type ChallengePage, type ChallengeStatus } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
  import { dayCount } from '#lib/challenges.ts';
  import { localToday } from '#lib/dates.ts';
  import {
    CHALLENGE_STATUSES,
    DEFAULT_CHALLENGE_STATUSES,
    readChallengeFilters,
    withQuery,
    writeChallengeFilters,
    type ChallengeFilters,
  } from '#lib/url-filters.ts';

  // The challenge list (specs/005-challenges-leaderboards-badges FR-025, data-model.md section 18
  // AppChallengeState). The filters live in the URL: read once, written back on every change with
  // no history entry; each change re-reads the list after a short pause, and a stale answer is dropped.
  const PAGE_SIZE = 20;
  const RELOAD_DELAY_MS = 250;
  const RANGE_MESSAGE = 'End on or after the start date.';
  const STATUS_LABELS: Record<ChallengeStatus, string> = { upcoming: 'Upcoming', active: 'Active', ended: 'Ended' };

  const today = localToday();

  let filters = $state<ChallengeFilters>(readChallengeFilters(page.url.searchParams));
  let challenges = $state<ChallengePage | null>(null);
  let listState = $state<'loading' | 'ready' | 'error'>('loading');
  let loadError = $state<string | null>(null);
  let reloadTimer: ReturnType<typeof setTimeout> | undefined;
  let latestRequest = 0;
  let firstLoad = true;

  const rangeInvalid = $derived(filters.from !== '' && filters.to !== '' && filters.to < filters.from);
  const lastPage = $derived(challenges ? Math.max(1, Math.ceil(challenges.total / challenges.pageSize)) : 1);

  $effect(() => {
    const current = $state.snapshot(filters) as ChallengeFilters;
    const target = withQuery('/challenges', writeChallengeFilters(current));
    const shown = untrack(() => page.url.pathname + page.url.search);
    if (target !== shown) {
      void goto(target, { replace: true, reset: false });
    }
    clearTimeout(reloadTimer);
    if (untrack(() => firstLoad)) {
      firstLoad = false;
      void load(current);
    } else {
      reloadTimer = setTimeout(() => void load(current), RELOAD_DELAY_MS);
    }
    return () => clearTimeout(reloadTimer);
  });

  async function load(current: ChallengeFilters) {
    const request = ++latestRequest;
    if (current.from !== '' && current.to !== '' && current.to < current.from) {
      // The range message is shown at the date fields; the service would refuse it the same way.
      return;
    }
    listState = 'loading';
    loadError = null;
    try {
      const result = await challengeApi.list({
        today,
        status: current.status,
        activityType: current.activityType,
        from: current.from,
        to: current.to,
        page: current.page,
        pageSize: PAGE_SIZE,
      });
      if (request === latestRequest) {
        challenges = result;
        listState = 'ready';
      }
    } catch (error) {
      if (request === latestRequest) {
        loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
        listState = 'error';
      }
    }
  }

  function retry() {
    void load($state.snapshot(filters) as ChallengeFilters);
  }

  function onStatus(status: ChallengeStatus, checked: boolean) {
    const next = CHALLENGE_STATUSES.filter((s) => (s === status ? checked : filters.status.includes(s)));
    filters.status = next.length > 0 ? next : [...DEFAULT_CHALLENGE_STATUSES];
    filters.page = 1;
  }

  function onType(value: string) {
    filters.activityType = value as ActivityType | '';
    filters.page = 1;
  }

  function onDate(field: 'from' | 'to', value: string) {
    filters[field] = value;
    filters.page = 1;
  }
</script>

<svelte:head>
  <title>Challenges · TeamPulse</title>
</svelte:head>

<div class="heading">
  <h1>Challenges</h1>
  <a class="badges-link" href="/challenges/badges">Badges</a>
</div>
<p class="intro">Join a challenge with your team. Days you mark as done on habits of its activity type count toward it.</p>

<form class="filters" aria-label="Filter challenges" onsubmit={(e) => e.preventDefault()}>
  <fieldset class="filter">
    <legend>Status</legend>
    {#each CHALLENGE_STATUSES as status (status)}
      <label class="check">
        <input type="checkbox" checked={filters.status.includes(status)} onchange={(e) => onStatus(status, e.currentTarget.checked)} />
        {STATUS_LABELS[status]}
      </label>
    {/each}
  </fieldset>
  <div class="filter">
    <label for="challenge-type">Activity type</label>
    <select id="challenge-type" value={filters.activityType} onchange={(e) => onType(e.currentTarget.value)}>
      <option value="">All types</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
      {/each}
    </select>
  </div>
  <div class="filter">
    <label for="challenge-from">From</label>
    <input id="challenge-from" type="date" value={filters.from} onchange={(e) => onDate('from', e.currentTarget.value)} />
  </div>
  <div class="filter">
    <label for="challenge-to">To</label>
    <input
      id="challenge-to"
      type="date"
      value={filters.to}
      aria-invalid={rangeInvalid}
      aria-describedby={rangeInvalid ? 'challenge-range-error' : undefined}
      onchange={(e) => onDate('to', e.currentTarget.value)}
    />
    {#if rangeInvalid}
      <p class="field-error" id="challenge-range-error">{RANGE_MESSAGE}</p>
    {/if}
  </div>
</form>

{#if rangeInvalid}
  <!-- Nothing to list for an impossible range: the message sits at the To field. -->
{:else if listState === 'error'}
  <div class="error" role="alert">
    <p>{loadError}</p>
    <button type="button" onclick={retry}>Retry</button>
  </div>
{:else if !challenges || (listState === 'loading' && challenges.items.length === 0)}
  <p>Loading challenges…</p>
{:else if challenges.items.length === 0}
  <p>No challenges match these filters.</p>
{:else}
  <ul class="list" aria-label="Challenges" aria-busy={listState === 'loading'}>
    {#each challenges.items as challenge (challenge.id)}
      <li class="challenge">
        <div class="title">
          <h2><a href="/challenges/{challenge.id}">{challenge.name}</a></h2>
          <span class="status {challenge.status}">{STATUS_LABELS[challenge.status]}</span>
          {#if challenge.joined}
            <span class="joined">Joined</span>
          {/if}
        </div>
        <dl>
          <dt>Activity type</dt>
          <dd>{activityTypeLabel(challenge.activityType)}</dd>
          <dt>Dates</dt>
          <dd>{challenge.startDate} to {challenge.endDate}</dd>
          <dt>Target</dt>
          <dd>{dayCount(challenge.target)}</dd>
          <dt>Last day to join</dt>
          <dd>{challenge.lastDayToJoin}</dd>
        </dl>
      </li>
    {/each}
  </ul>
  {#if lastPage > 1}
    <nav class="pager" aria-label="Challenge pages">
      <button type="button" class="secondary" disabled={filters.page <= 1} onclick={() => (filters.page -= 1)}>Previous</button>
      <span>Page {filters.page} of {lastPage} · {challenges.total} challenges</span>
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

  .intro {
    margin: var(--tp-space-2) 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  a {
    color: var(--tp-color-primary);
  }

  .badges-link {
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
    align-content: start;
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

  select,
  input[type='date'] {
    padding: var(--tp-space-1) var(--tp-space-2);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
  }

  .field-error {
    margin: 0;
    color: var(--tp-color-danger);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-bold);
  }

  .list {
    display: grid;
    gap: var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .challenge {
    padding: var(--tp-space-4);
    background: var(--tp-color-surface);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
    box-shadow: var(--tp-elevation-1);
  }

  .title {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--tp-space-2) var(--tp-space-3);
    margin-block-end: var(--tp-space-2);
  }

  h2 {
    margin: 0;
    font-size: var(--tp-font-size-lg);
    overflow-wrap: anywhere;
  }

  .status,
  .joined {
    padding: 0 var(--tp-space-2);
    border-radius: var(--tp-radius-full);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-bold);
  }

  .status {
    background: var(--tp-color-status-unlogged);
    color: var(--tp-color-status-unlogged-text);
  }

  .status.active {
    background: var(--tp-color-status-active);
    color: var(--tp-color-status-active-text);
  }

  .status.ended {
    background: var(--tp-color-status-archived);
    color: var(--tp-color-status-archived-text);
  }

  .joined {
    background: var(--tp-color-status-done);
    color: var(--tp-color-status-done-text);
  }

  dl {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-1) var(--tp-space-4);
    margin: 0;
    font-size: var(--tp-font-size-sm);
  }

  dt {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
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
