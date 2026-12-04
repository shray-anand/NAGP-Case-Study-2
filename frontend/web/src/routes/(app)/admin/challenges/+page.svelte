<script lang="ts">
  import { onMount } from 'svelte';
  import { ApiProblem, GENERIC_ERROR, challengeApi, type ActivityType, type Challenge, type ChallengePage, type ChallengeStatus } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, activityTypeLabel } from '#lib/activity-types.ts';
  import { dayCount } from '#lib/challenges.ts';
  import ErrorSummary from '#lib/components/ErrorSummary.svelte';
  import FormField from '#lib/components/FormField.svelte';
  import { localToday } from '#lib/dates.ts';
  import { CHALLENGE_STATUSES } from '#lib/url-filters.ts';

  // Administrators create challenges and delete those nobody has joined (specs/005 US1, FR-001 to
  // FR-003, data-model.md section 18 AppChallengeState). The service enforces the role and every rule.
  const PAGE_SIZE = 20;
  const HAS_PARTICIPANTS = "People have joined this challenge, so it can't be deleted.";
  const STATUS_LABELS: Record<ChallengeStatus, string> = { upcoming: 'Upcoming', active: 'Active', ended: 'Ended' };
  const labels = {
    name: 'Name',
    description: 'Description',
    activityType: 'Activity type',
    startDate: 'Start date',
    endDate: 'End date',
    target: 'Target days',
    today: 'Your date',
  };

  const today = localToday();

  let pageNumber = $state(1);
  let challenges = $state<ChallengePage | null>(null);
  let loadError = $state<string | null>(null);
  /** A message per row, after a refused delete. */
  let rowMessages = $state<Record<string, string>>({});
  let deleting = $state<string | null>(null);

  let name = $state('');
  let description = $state('');
  let activityType = $state<ActivityType | ''>('');
  let startDate = $state(today);
  let endDate = $state('');
  /** A number input's bound value: null while empty. */
  let target = $state<number | null>(null);
  let fieldErrors = $state<Record<string, string[]>>({});
  let formMessage = $state<string | null>(null);
  let created = $state<string | null>(null);
  let saving = $state(false);

  const lastPage = $derived(challenges ? Math.max(1, Math.ceil(challenges.total / challenges.pageSize)) : 1);

  async function load(target: number) {
    loadError = null;
    try {
      challenges = await challengeApi.list({ today, status: CHALLENGE_STATUSES, page: target, pageSize: PAGE_SIZE });
      pageNumber = target;
    } catch (error) {
      loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  }

  async function create(event: SubmitEvent) {
    event.preventDefault();
    if (saving) {
      return;
    }
    saving = true;
    fieldErrors = {};
    formMessage = null;
    created = null;
    try {
      const challenge = await challengeApi.create(
        {
          name,
          description: description.trim() === '' ? null : description,
          // Unchosen or malformed values are sent as-is, so the service answers with each field's message.
          activityType: activityType as ActivityType,
          startDate,
          endDate,
          // An empty target is sent as null, so the service answers with the field's message.
          target: target as number,
        },
        today,
      );
      created = challenge.name;
      name = '';
      description = '';
      activityType = '';
      endDate = '';
      target = null;
      await load(pageNumber);
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 400) {
        const { today: todayErrors, ...rest } = error.fieldErrors;
        fieldErrors = rest;
        formMessage = todayErrors?.[0] ?? null;
      } else {
        formMessage = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      saving = false;
    }
  }

  async function remove(challenge: Challenge) {
    if (deleting !== null || !window.confirm(`Delete “${challenge.name}”? This can't be undone.`)) {
      return;
    }
    deleting = challenge.id;
    rowMessages = Object.fromEntries(Object.entries(rowMessages).filter(([id]) => id !== challenge.id));
    try {
      await challengeApi.remove(challenge.id);
      await load(pageNumber);
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 409) {
        rowMessages = { ...rowMessages, [challenge.id]: HAS_PARTICIPANTS };
      } else if (error instanceof ApiProblem && error.status === 404) {
        // Already gone: show the list as it is now.
        await load(pageNumber);
      } else {
        rowMessages = { ...rowMessages, [challenge.id]: error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR };
      }
    } finally {
      deleting = null;
    }
  }

  onMount(() => {
    void load(1);
  });
</script>

<svelte:head>
  <title>Challenges · Administration · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/admin">Administration</a> / Challenges</p>
<h1>Challenges</h1>

<section class="panel" aria-labelledby="create-heading">
  <h2 id="create-heading">Create a challenge</h2>
  <ErrorSummary errors={fieldErrors} {labels} message={formMessage} />
  {#if created}
    <p class="success" role="status">Created “{created}”.</p>
  {/if}
  <form onsubmit={create} novalidate>
    <FormField id="name" label={labels.name} hint="Up to 80 characters." bind:value={name} errors={fieldErrors.name} required />

    <FormField id="description" label={labels.description} hint="Optional. Up to 500 characters." errors={fieldErrors.description}>
      {#snippet control({ id, describedBy, invalid })}
        <textarea {id} rows="3" bind:value={description} aria-describedby={describedBy} aria-invalid={invalid}></textarea>
      {/snippet}
    </FormField>

    <FormField id="activityType" label={labels.activityType} hint="Days of habits of this type count." errors={fieldErrors.activityType} required>
      {#snippet control({ id, describedBy, invalid })}
        <select {id} bind:value={activityType} aria-describedby={describedBy} aria-invalid={invalid} required>
          <option value="" disabled>Choose an activity type</option>
          {#each ACTIVITY_TYPES as type (type)}
            <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
          {/each}
        </select>
      {/snippet}
    </FormField>

    <FormField id="startDate" label={labels.startDate} hint="Today or later." errors={fieldErrors.startDate} required>
      {#snippet control({ id, describedBy, invalid })}
        <input {id} type="date" bind:value={startDate} aria-describedby={describedBy} aria-invalid={invalid} required />
      {/snippet}
    </FormField>

    <FormField id="endDate" label={labels.endDate} hint="At most 90 days, counting both ends." errors={fieldErrors.endDate} required>
      {#snippet control({ id, describedBy, invalid })}
        <input {id} type="date" bind:value={endDate} aria-describedby={describedBy} aria-invalid={invalid} required />
      {/snippet}
    </FormField>

    <FormField id="target" label={labels.target} hint="Done days each participant aims for, up to the challenge's number of days." errors={fieldErrors.target} required>
      {#snippet control({ id, describedBy, invalid })}
        <input {id} type="number" min="1" max="90" step="1" inputmode="numeric" bind:value={target} aria-describedby={describedBy} aria-invalid={invalid} required />
      {/snippet}
    </FormField>

    <button type="submit" disabled={saving}>{saving ? 'Creating…' : 'Create challenge'}</button>
  </form>
</section>

<section aria-labelledby="list-heading">
  <h2 id="list-heading">All challenges</h2>
  {#if loadError}
    <p class="error" role="alert">{loadError}</p>
  {:else if !challenges}
    <p>Loading challenges…</p>
  {:else if challenges.items.length === 0}
    <p>No challenges yet.</p>
  {:else}
    <table>
      <thead>
        <tr>
          <th scope="col">Name</th>
          <th scope="col">Activity type</th>
          <th scope="col">Dates</th>
          <th scope="col">Target</th>
          <th scope="col">Status</th>
          <th scope="col"><span class="visually-hidden">Actions</span></th>
        </tr>
      </thead>
      <tbody>
        {#each challenges.items as challenge (challenge.id)}
          <tr>
            <td>{challenge.name}</td>
            <td>{activityTypeLabel(challenge.activityType)}</td>
            <td>{challenge.startDate} to {challenge.endDate}</td>
            <td>{dayCount(challenge.target)}</td>
            <td>{STATUS_LABELS[challenge.status]}</td>
            <td class="actions">
              <button type="button" class="danger" disabled={deleting !== null} onclick={() => remove(challenge)} aria-label="Delete {challenge.name}">
                {deleting === challenge.id ? 'Deleting…' : 'Delete'}
              </button>
              {#if rowMessages[challenge.id]}
                <p class="row-message" role="status">{rowMessages[challenge.id]}</p>
              {/if}
            </td>
          </tr>
        {/each}
      </tbody>
    </table>
    {#if lastPage > 1}
      <nav class="pager" aria-label="Challenge pages">
        <button type="button" class="secondary" disabled={pageNumber <= 1} onclick={() => load(pageNumber - 1)}>Previous</button>
        <span>Page {pageNumber} of {lastPage} · {challenges.total} challenges</span>
        <button type="button" class="secondary" disabled={pageNumber >= lastPage} onclick={() => load(pageNumber + 1)}>Next</button>
      </nav>
    {/if}
  {/if}
</section>

<style>
  .crumbs {
    margin: 0 0 var(--tp-space-2);
    color: var(--tp-color-text-muted);
  }

  .crumbs a {
    color: var(--tp-color-primary);
  }

  h1 {
    margin: 0 0 var(--tp-space-6);
    font-size: var(--tp-font-size-xl);
  }

  h2 {
    margin: 0 0 var(--tp-space-4);
    font-size: var(--tp-font-size-lg);
  }

  .panel {
    margin-block-end: var(--tp-space-8);
    padding: var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
  }

  textarea,
  select,
  input {
    padding: var(--tp-space-1) var(--tp-space-2);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface);
    color: var(--tp-color-text);
    font: inherit;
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

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  button.secondary {
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-primary);
  }

  button.danger {
    padding: var(--tp-space-1) var(--tp-space-3);
    border-color: var(--tp-color-danger);
    background: var(--tp-color-surface);
    color: var(--tp-color-danger);
  }

  .success {
    color: var(--tp-color-success);
    font-weight: var(--tp-font-weight-bold);
  }

  .error,
  .row-message {
    color: var(--tp-color-danger);
  }

  .row-message {
    margin: var(--tp-space-1) 0 0;
    font-size: var(--tp-font-size-sm);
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
    vertical-align: top;
  }

  .visually-hidden {
    position: absolute;
    inline-size: 1px;
    block-size: 1px;
    overflow: hidden;
    clip-path: inset(50%);
    white-space: nowrap;
  }

  .pager {
    display: flex;
    align-items: center;
    gap: var(--tp-space-4);
    margin-block-start: var(--tp-space-4);
  }
</style>
