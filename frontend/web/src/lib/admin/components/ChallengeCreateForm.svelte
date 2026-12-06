<!--
  The create-challenge form (specs/005 US1, FR-001): each field with its hint and 400 message, the
  summary naming every field in error, and the created challenge's name once the service confirms it.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { TARGET_MAX, TARGET_MIN } from '../constants.ts';
  import type { AdminChallengesProps } from '../types.ts';

  let { admin }: AdminChallengesProps = $props();
  const form = $derived(admin.form);
  const labels = m.challengeLabels;

  function submit(event: SubmitEvent): void {
    event.preventDefault();
    void admin.create();
  }
</script>

<form onsubmit={submit} novalidate>
  <tp-form-layout columns={2} message={form.message} errors={form.errors}>
    {#if form.created}
      <p class="created" role="status">{m.createdName(form.created)}</p>
    {/if}
    <tp-form-field label={labels.name} controlId="name" hint={m.nameHint} error={form.errorOf('name')} required>
      <input id="name" bind:value={form.name} required />
    </tp-form-field>
    <tp-form-field
      label={labels.activityType}
      controlId="activityType"
      hint={m.activityTypeHint}
      error={form.errorOf('activityType')}
      required
    >
      <select id="activityType" bind:value={form.activityType} required>
        <option value="" disabled>{m.chooseActivityType}</option>
        {#each ACTIVITY_TYPES as type (type)}
          <option value={type}>{activityTypeLabel(type)}</option>
        {/each}
      </select>
    </tp-form-field>
    <tp-form-field
      label={labels.description}
      controlId="description"
      hint={m.descriptionHint}
      error={form.errorOf('description')}
    >
      <textarea id="description" rows="3" bind:value={form.description}></textarea>
    </tp-form-field>
    <tp-form-field label={labels.target} controlId="target" hint={m.targetHint} error={form.errorOf('target')} required>
      <input
        id="target"
        type="number"
        min={TARGET_MIN}
        max={TARGET_MAX}
        step="1"
        inputmode="numeric"
        bind:value={form.target}
        required
      />
    </tp-form-field>
    <tp-form-field
      label={labels.startDate}
      controlId="startDate"
      hint={m.startDateHint}
      error={form.errorOf('startDate')}
      required
    >
      <input id="startDate" type="date" bind:value={form.startDate} required />
    </tp-form-field>
    <tp-form-field
      label={labels.endDate}
      controlId="endDate"
      hint={m.endDateHint}
      error={form.errorOf('endDate')}
      required
    >
      <input id="endDate" type="date" bind:value={form.endDate} required />
    </tp-form-field>
    <tp-button slot="actions" variant="primary">
      <button type="submit" disabled={form.saving}>{form.saving ? m.creating : m.createChallengeButton}</button>
    </tp-button>
  </tp-form-layout>
</form>

<style>
  .created {
    margin: 0;
    font-weight: var(--tp-font-weight-medium);
  }
</style>
