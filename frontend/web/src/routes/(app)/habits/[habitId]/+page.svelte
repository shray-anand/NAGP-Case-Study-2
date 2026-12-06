<!--
  One habit's page (specs/003 contracts/web-routes.md, FR-011): its owner sees the streak, the week
  ribbon, the edit form and the status actions; a teammate sees a read-only summary. An inactive
  habit's ribbon is read-only. HabitDetailState holds every load, log and change.
-->
<script lang="ts">
  import { untrack } from 'svelte';
  import { page } from '$app/state';
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { loadState } from '#lib/core/area.svelte.ts';
  import HabitEditForm from '#lib/habits/components/HabitEditForm.svelte';
  import HabitStatusActions from '#lib/habits/components/HabitStatusActions.svelte';
  import { commonMessages } from '#lib/messages/common.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { HabitDetailState } from '#lib/pages/habit-detail-state.svelte.ts';

  // A new state per habit: SvelteKit keeps the page when only the habit ID changes. The load is
  // untracked, so the state it reads never restarts it.
  const detail = $derived(new HabitDetailState(page.params.habitId ?? ''));
  $effect(() => {
    const current = detail;
    untrack(() => void current.load());
    return () => current.dispose();
  });

  const habit = $derived(detail.habit.value);
  const streak = $derived(detail.streaks.get(detail.habitId));
  const meta = $derived(
    habit
      ? m.meta([
          activityTypeLabel(habit.activityType),
          habit.visibility === 'team-shared' ? m.shared : m.private,
          ...(habit.completedOn ? [m.completedOn(habit.completedOn)] : []),
        ])
      : null,
  );
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(habit?.name ?? m.habit)}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.listTitle}><a href="/habits">{m.listTitle}</a></nav>

  {#if detail.notFound}
    <tp-page-header heading={m.notFoundTitle}></tp-page-header>
    <p class="error" role="alert">{m.notFound}</p>
  {:else if detail.habit.state === 'unavailable'}
    <p class="error" role="alert">{detail.habit.message}</p>
  {:else if !habit}
    <p class="note">{commonMessages.loading}</p>
  {:else}
    <tp-page-header heading={habit.name} lead={meta}>
      <div slot="actions" class="tp-cluster">
        <tp-status-badge status={habit.status}></tp-status-badge>
        {#if habit.ownedByCaller}
          <tp-streak
            state={loadState(detail.streaks.area.state)}
            current={streak.currentStreak}
            longest={streak.longestStreak}
          ></tp-streak>
        {/if}
      </div>
    </tp-page-header>

    {#if !habit.ownedByCaller}
      {#if habit.description}
        <p>{habit.description}</p>
      {/if}
      <p class="note">{m.teammateNote}</p>
    {:else}
      {#if detail.editor.notice}
        <p class="success" role="status">{detail.editor.notice}</p>
      {/if}

      <tp-section
        heading={m.weekHeading}
        state={loadState(detail.entries.state)}
        unavailableText={detail.entries.message ?? undefined}
      >
        {#if habit.status !== 'active'}
          <p class="note">{m.cannotLog(habit.status)}</p>
        {/if}
        {#if detail.ribbon}
          <tp-week-ribbon
            label={habit.name}
            days={detail.ribbon}
            readOnly={habit.status !== 'active'}
            pendingDay={detail.logger.pendingDay}
            message={detail.logger.message}
            canRetry={detail.logger.canRetry}
            ontpLog={(event) => detail.logger.log(event.detail.day, event.detail.status)}
            ontpRetry={() => detail.logger.retry()}
          ></tp-week-ribbon>
        {/if}
      </tp-section>

      {#if habit.status !== 'archived'}
        <tp-section heading={m.editHeading} state="ready">
          <HabitEditForm {detail} />
          <HabitStatusActions {detail} />
        </tp-section>
      {:else if detail.editor.message}
        <p class="error" role="alert">{detail.editor.message}</p>
      {/if}
    {/if}
  {/if}
</div>

<style>
  .note {
    margin: 0;
    color: var(--tp-color-text-muted);
  }

  .error {
    margin: 0;
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }

  .success {
    margin: 0;
    font-weight: var(--tp-font-weight-medium);
  }
</style>
