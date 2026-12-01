<script lang="ts">
  import { onDestroy } from 'svelte';
  import { page } from '$app/state';
  import {
    ApiProblem,
    GENERIC_ERROR,
    habitApi,
    trackingApi,
    type ActivityEntry,
    type Habit,
    type Streak,
    type Visibility,
  } from '#lib/api/client.ts';
  import { activityTypeLabel } from '#lib/activity-types.ts';
  import DayLogControls from '#lib/components/DayLogControls.svelte';
  import ErrorSummary from '#lib/components/ErrorSummary.svelte';
  import FormField from '#lib/components/FormField.svelte';
  import { dayLabel, localToday, loggableDays } from '#lib/dates.ts';
  import { watchStreak } from '#lib/streaks.ts';

  const NOT_FOUND = "This habit doesn't exist or isn't shared with you.";
  const labels = { name: 'Name', description: 'Description', visibility: 'Who can see it' };

  const habitId = $derived(page.params.habitId ?? '');
  const today = localToday();

  let habit = $state<Habit | null>(null);
  let notFound = $state(false);
  let loadError = $state<string | null>(null);
  let entries = $state<Record<string, ActivityEntry>>({});
  let entriesError = $state<string | null>(null);

  // The owner's streak for this habit (specs/004-event-pipeline-streaks data-model.md section 11).
  // A failed read marks only the streak unavailable: the days and the form still work (FR-025).
  let streak = $state<Streak | null>(null);
  let streakState = $state<'loading' | 'ready' | 'unavailable'>('loading');
  /** The watch after a log: aborted by the next log, a reload and leaving the page. */
  let watch: AbortController | null = null;
  /** A day was logged while the streak was loading: the reading may predate it, so it is watched once loaded. */
  let watchAfterLoad = false;

  let name = $state('');
  let description = $state('');
  let visibility = $state<Visibility>('private');
  let fieldErrors = $state<Record<string, string[]>>({});
  let formMessage = $state<string | null>(null);
  let notice = $state<string | null>(null);
  let saving = $state(false);

  // Today and the 7 days before, from the local date the habit was created, newest first (FR-015).
  const days = $derived(habit ? loggableDays(habit.createdAt, today).reverse() : []);
  const canLog = $derived(habit?.ownedByCaller === true && habit.status === 'active');

  $effect(() => {
    void load(habitId);
  });

  onDestroy(() => {
    watchAfterLoad = false;
    stopWatch();
  });

  async function load(id: string) {
    stopWatch();
    loadError = null;
    notFound = false;
    try {
      show(await habitApi.getHabit(id));
    } catch (error) {
      habit = null;
      if (error instanceof ApiProblem && error.status === 404) {
        notFound = true;
      } else {
        loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
      return;
    }
    if (habit?.ownedByCaller) {
      await Promise.all([loadEntries(), loadStreak(id)]);
    }
  }

  async function loadStreak(id: string) {
    streak = null;
    streakState = 'loading';
    watchAfterLoad = false;
    try {
      const value = await trackingApi.getStreak(id, today);
      if (id === habit?.id) {
        streak = value;
        streakState = 'ready';
      }
    } catch {
      if (id === habit?.id) {
        streakState = 'unavailable';
      }
    }
    if (id === habit?.id && watchAfterLoad) {
      watchAfterLoad = false;
      void refreshStreak(true);
    }
  }

  function stopWatch() {
    watch?.abort();
    watch = null;
  }

  // The streak trails the log by a few seconds: re-read it until it changes (clarification Q4).
  // When the baseline may be out of date (an earlier watch hadn't seen its change yet, or the streak
  // was loading during the log), the first change may not be this log's: the watch then follows
  // every reading until its timeout, so the page ends on the latest value.
  async function refreshStreak(outdatedBaseline = false) {
    if (habit && streakState === 'loading') {
      watchAfterLoad = true;
      return;
    }
    if (!habit || !streak || streakState !== 'ready') {
      return;
    }
    const running = watch !== null;
    stopWatch();
    const current = new AbortController();
    watch = current;
    const show = (value: Streak) => {
      if (!current.signal.aborted) {
        streak = value;
      }
    };
    const next = await watchStreak(habit.id, streak, today, {
      signal: current.signal,
      ...(outdatedBaseline || running ? { follow: show } : {}),
    });
    if (current.signal.aborted) {
      return;
    }
    watch = null;
    show(next);
  }

  function show(value: Habit) {
    habit = value;
    name = value.name;
    description = value.description ?? '';
    visibility = value.visibility;
  }

  async function loadEntries() {
    if (!habit || days.length === 0) {
      return;
    }
    entriesError = null;
    try {
      const result = await trackingApi.listEntries({ habitId: habit.id, from: days.at(-1), to: days[0], pageSize: 100 });
      entries = Object.fromEntries(result.items.map((entry) => [entry.activityDate, entry]));
    } catch (error) {
      entriesError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  }

  async function save(event: SubmitEvent) {
    event.preventDefault();
    if (!habit || saving) {
      return;
    }
    saving = true;
    fieldErrors = {};
    formMessage = null;
    notice = null;
    try {
      show(
        await habitApi.updateHabit(habit.id, {
          name,
          description: description.trim() === '' ? null : description,
          visibility,
          activityType: habit.activityType,
        }),
      );
      notice = 'Saved.';
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 400) {
        fieldErrors = error.fieldErrors;
      } else {
        formMessage = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      saving = false;
    }
  }

  async function setStatus(status: 'completed' | 'archived') {
    if (!habit || saving) {
      return;
    }
    const question =
      status === 'completed'
        ? 'Mark this habit as completed? Completion is final: its days can no longer be logged.'
        : 'Archive this habit? It will no longer be logged, shown to your team or editable.';
    if (!confirm(question)) {
      return;
    }
    saving = true;
    formMessage = null;
    notice = null;
    try {
      show(await habitApi.setHabitStatus(habit.id, { status }));
      notice = status === 'completed' ? 'Marked as completed.' : 'Archived.';
    } catch (error) {
      formMessage = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    } finally {
      saving = false;
    }
  }

  function logged(entry: ActivityEntry) {
    entries[entry.activityDate] = entry;
    void refreshStreak();
  }

  // A 409 means the habit is no longer active: reload it so the page shows its real status.
  async function conflicted() {
    await load(habitId);
  }
</script>

<svelte:head>
  <title>{habit ? habit.name : 'Habit'} · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/habits">Habits</a> / {habit ? habit.name : 'Habit'}</p>

{#if notFound}
  <h1>Habit not found</h1>
  <p class="error" role="alert">{NOT_FOUND}</p>
{:else if loadError}
  <p class="error" role="alert">{loadError}</p>
{:else if !habit}
  <p>Loading…</p>
{:else}
  <div class="title">
    <h1>{habit.name}</h1>
    <tp-status-badge status={habit.status}></tp-status-badge>
    {#if habit.ownedByCaller}
      <tp-streak state={streakState} current={streak?.currentStreak ?? 0} longest={streak?.longestStreak ?? 0}></tp-streak>
    {/if}
  </div>
  <p class="meta">
    {activityTypeLabel(habit.activityType)} · {habit.visibility === 'team-shared' ? 'Shared with team' : 'Private'}
    {#if habit.completedOn}
      · Completed on {habit.completedOn}
    {/if}
  </p>

  {#if !habit.ownedByCaller}
    {#if habit.description}
      <p class="description">{habit.description}</p>
    {/if}
    <p class="note">A teammate shares this habit with your team. Only its owner can change or log it.</p>
  {:else}
    {#if notice}
      <p class="success" role="status">{notice}</p>
    {/if}

    <section class="panel" aria-labelledby="days-heading">
      <h2 id="days-heading">Days</h2>
      {#if !canLog}
        <p class="note">This habit is {habit.status}: its days are shown but can no longer be logged.</p>
      {/if}
      {#if entriesError}
        <p class="error" role="alert">{entriesError}</p>
      {/if}
      <ol class="days">
        {#each days as day (day)}
          {@const entry = entries[day]}
          <li class="day">
            <span class="day-label">{dayLabel(day, today)}</span>
            <tp-status-badge status={entry?.status ?? 'unlogged'}></tp-status-badge>
            {#if canLog}
              <DayLogControls
                habitId={habit.id}
                {day}
                label="{habit.name}, {dayLabel(day, today)}"
                current={entry?.status ?? null}
                onlogged={logged}
                onconflict={conflicted}
              />
            {/if}
          </li>
        {/each}
      </ol>
    </section>

    {#if habit.status !== 'archived'}
      <section class="panel" aria-labelledby="edit-heading">
        <h2 id="edit-heading">Edit</h2>
        <ErrorSummary errors={fieldErrors} {labels} message={formMessage} />
        <form onsubmit={save} novalidate>
          <FormField id="name" label={labels.name} hint="Up to 80 characters." bind:value={name} errors={fieldErrors.name} required />
          <FormField id="description" label={labels.description} hint="Optional. Up to 500 characters." errors={fieldErrors.description}>
            {#snippet control({ id, describedBy, invalid })}
              <textarea {id} rows="3" bind:value={description} aria-describedby={describedBy} aria-invalid={invalid}></textarea>
            {/snippet}
          </FormField>
          <div class="field">
            <span class="label">Activity type</span>
            <span class="readonly" id="activity-type">{activityTypeLabel(habit.activityType)} (can't be changed)</span>
          </div>
          <FormField id="visibility" label={labels.visibility} errors={fieldErrors.visibility}>
            {#snippet control({ id, describedBy, invalid })}
              <select {id} bind:value={visibility} aria-describedby={describedBy} aria-invalid={invalid}>
                <option value="private">Only me</option>
                <option value="team-shared">My team (read-only)</option>
              </select>
            {/snippet}
          </FormField>
          <button type="submit" disabled={saving}>Save changes</button>
        </form>
      </section>

      <section class="panel actions" aria-label="Habit status">
        {#if habit.status === 'active'}
          <button type="button" class="secondary" disabled={saving} onclick={() => setStatus('completed')}>Mark completed</button>
        {/if}
        <button type="button" class="secondary" disabled={saving} onclick={() => setStatus('archived')}>Archive</button>
      </section>
    {:else if formMessage}
      <p class="error" role="alert">{formMessage}</p>
    {/if}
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

  .title {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--tp-space-3);
  }

  h1 {
    margin: 0;
    font-size: var(--tp-font-size-xl);
    overflow-wrap: anywhere;
  }

  h2 {
    margin: 0 0 var(--tp-space-3);
    font-size: var(--tp-font-size-lg);
  }

  .meta,
  .note,
  .description {
    margin: var(--tp-space-2) 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  .panel {
    margin-block-end: var(--tp-space-6);
    padding: var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
  }

  .panel .note {
    margin-block-start: 0;
  }

  .days {
    display: grid;
    gap: var(--tp-space-3);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .day {
    display: grid;
    grid-template-columns: 8rem auto 1fr;
    align-items: center;
    gap: var(--tp-space-3);
  }

  .day-label {
    font-weight: var(--tp-font-weight-bold);
  }

  form {
    max-inline-size: 32rem;
  }

  .field {
    display: grid;
    gap: var(--tp-space-1);
    margin-block-end: var(--tp-space-4);
  }

  .label {
    font-weight: var(--tp-font-weight-bold);
  }

  .readonly {
    color: var(--tp-color-text-muted);
  }

  textarea {
    padding: var(--tp-space-2) var(--tp-space-3);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface);
    color: var(--tp-color-text);
    font: inherit;
    resize: vertical;
  }

  .actions {
    display: flex;
    gap: var(--tp-space-3);
  }

  button {
    padding: var(--tp-space-2) var(--tp-space-4);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    font: inherit;
    cursor: pointer;
  }

  button.secondary {
    background: var(--tp-color-surface);
    color: var(--tp-color-primary);
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }

  .success {
    color: var(--tp-color-success);
  }

  @media (max-width: 40rem) {
    .day {
      grid-template-columns: 1fr auto;
    }
  }
</style>
