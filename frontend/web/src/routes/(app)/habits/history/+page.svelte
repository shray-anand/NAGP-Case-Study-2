<!--
  The activity history (FR-008; specs/003 US4, contracts/web-routes.md): every entry of the member's
  habits, filtered by habit, type, status and date range in the URL. HistoryState holds the loads.
-->
<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import Pager from '#lib/core/components/Pager.svelte';
  import { dayLabel } from '#lib/core/dates.ts';
  import HistoryFilterForm from '#lib/habits/components/HistoryFilterForm.svelte';
  import { commonMessages } from '#lib/messages/common.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { HistoryState } from '#lib/pages/history-state.svelte.ts';

  const history = new HistoryState(page.url.searchParams);
  onMount(() => history.start());

  // The URL is the source of truth: every filter change is written back, then the list reloads.
  $effect(() => {
    const target = history.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    void history.load();
  });
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.historyTitle)}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.listTitle}><a href="/habits">{m.listTitle}</a></nav>
  <tp-page-header heading={m.historyTitle}></tp-page-header>

  <HistoryFilterForm {history} />

  {#if history.rangeError}
    <p class="error" role="alert">{history.rangeError}</p>
  {:else}
    <tp-section
      heading={m.entriesTitle}
      state={history.entries.state}
      unavailableText={history.entries.message ?? undefined}
    >
      <table>
        <thead>
          <tr>
            <th scope="col">{m.day}</th>
            <th scope="col">{m.habit}</th>
            <th scope="col">{m.activityType}</th>
            <th scope="col">{m.status}</th>
          </tr>
        </thead>
        <tbody>
          {#each history.entries.value?.items ?? [] as entry (entry.id)}
            <tr>
              <td class="tp-numeric">{dayLabel(entry.activityDate, history.today)}</td>
              <td><a href="/habits/{entry.habitId}">{history.nameOf(entry.habitId) ?? m.habit}</a></td>
              <td>{activityTypeLabel(entry.activityType)}</td>
              <td><tp-status-badge status={entry.status}></tp-status-badge></td>
            </tr>
          {/each}
        </tbody>
      </table>
      <Pager
        label={m.historyPages}
        page={history.filters.page}
        last={history.lastPage}
        summary={m.entryPageOf(history.filters.page, history.lastPage, history.entries.value?.total ?? 0)}
        onturn={(by) => history.change({ page: history.filters.page + by })}
      />
      <tp-empty-state slot="empty" message={m.noEntries}></tp-empty-state>
    </tp-section>
  {/if}
</div>

<style>
  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }

  table {
    inline-size: 100%;
    margin-block-end: var(--tp-space-4);
    border-collapse: collapse;
  }

  th,
  td {
    padding: var(--tp-space-2) var(--tp-space-3);
    border-block-end: var(--tp-size-hairline) solid var(--tp-color-border);
    text-align: start;
  }

  thead th {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-medium);
  }
</style>
