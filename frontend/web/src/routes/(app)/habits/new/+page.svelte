<script lang="ts">
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { ApiProblem, GENERIC_ERROR, habitApi, type ActivityType, type Visibility } from '#lib/api/client.ts';
  import { ACTIVITY_TYPE_LABELS, ACTIVITY_TYPES, isActivityType } from '#lib/activity-types.ts';
  import ErrorSummary from '#lib/components/ErrorSummary.svelte';
  import FormField from '#lib/components/FormField.svelte';

  const labels = { name: 'Name', description: 'Description', activityType: 'Activity type', visibility: 'Who can see it' };

  let name = $state('');
  let description = $state('');
  // A challenge page links here with its type preselected (specs/005-challenges-leaderboards-badges FR-005).
  const preselected = page.url.searchParams.get('activityType');
  let activityType = $state<ActivityType | ''>(isActivityType(preselected) ? preselected : '');
  let visibility = $state<Visibility>('private');
  let fieldErrors = $state<Record<string, string[]>>({});
  let formMessage = $state<string | null>(null);
  let saving = $state(false);

  async function create(event: SubmitEvent) {
    event.preventDefault();
    if (saving) {
      return;
    }
    saving = true;
    fieldErrors = {};
    formMessage = null;
    try {
      const habit = await habitApi.createHabit({
        name,
        description: description.trim() === '' ? null : description,
        // An unchosen type is sent as-is, so the service answers with the field's message.
        activityType: activityType as ActivityType,
        visibility,
      });
      await goto(`/habits/${habit.id}`);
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
</script>

<svelte:head>
  <title>New habit · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/habits">Habits</a> / New habit</p>
<h1>New habit</h1>

<ErrorSummary errors={fieldErrors} {labels} message={formMessage} />
<form onsubmit={create} novalidate>
  <FormField id="name" label={labels.name} hint="Up to 80 characters." bind:value={name} errors={fieldErrors.name} required />

  <FormField id="description" label={labels.description} hint="Optional. Up to 500 characters." errors={fieldErrors.description}>
    {#snippet control({ id, describedBy, invalid })}
      <textarea {id} rows="3" bind:value={description} aria-describedby={describedBy} aria-invalid={invalid}></textarea>
    {/snippet}
  </FormField>

  <FormField id="activityType" label={labels.activityType} hint="It can't be changed later." errors={fieldErrors.activityType} required>
    {#snippet control({ id, describedBy, invalid })}
      <select {id} bind:value={activityType} aria-describedby={describedBy} aria-invalid={invalid} required>
        <option value="" disabled>Choose an activity type</option>
        {#each ACTIVITY_TYPES as type (type)}
          <option value={type}>{ACTIVITY_TYPE_LABELS[type]}</option>
        {/each}
      </select>
    {/snippet}
  </FormField>

  <FormField id="visibility" label={labels.visibility} errors={fieldErrors.visibility}>
    {#snippet control({ id, describedBy, invalid })}
      <select {id} bind:value={visibility} aria-describedby={describedBy} aria-invalid={invalid}>
        <option value="private">Only me</option>
        <option value="team-shared">My team (read-only)</option>
      </select>
    {/snippet}
  </FormField>

  <button type="submit" disabled={saving}>{saving ? 'Creating…' : 'Create habit'}</button>
</form>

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

  form {
    max-inline-size: 32rem;
  }

  textarea {
    padding: var(--tp-space-2) var(--tp-space-3);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
    resize: vertical;
  }

  button {
    padding: var(--tp-space-2) var(--tp-space-4);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    font: inherit;
    font-weight: var(--tp-font-weight-bold);
    cursor: pointer;
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }
</style>
