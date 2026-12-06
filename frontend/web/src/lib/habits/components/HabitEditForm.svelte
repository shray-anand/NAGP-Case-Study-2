<!--
  The habit page's edit form (specs/003 contracts/web-routes.md, FR-036): the shared habit fields,
  with the activity type shown but fixed. A 400 names each field in the summary and under the field.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import type { HabitDetailProps } from '../types.ts';
  import HabitFields from './HabitFields.svelte';

  let { detail }: HabitDetailProps = $props();
  const habit = $derived(detail.habit.value);

  function submit(event: SubmitEvent): void {
    event.preventDefault();
    void detail.save();
  }
</script>

{#if habit}
  <form onsubmit={submit} novalidate>
    <tp-form-layout message={detail.editor.message} errors={detail.editor.errors}>
      <HabitFields fields={detail.editor}>
        {#snippet activityType()}
          <tp-form-field label={m.activityType} controlId="activity-type">
            <input id="activity-type" value={m.fixedType(activityTypeLabel(habit.activityType))} readonly />
          </tp-form-field>
        {/snippet}
      </HabitFields>
      <tp-button slot="actions" variant="primary">
        <button type="submit" disabled={detail.editor.saving}>{m.saveChanges}</button>
      </tp-button>
    </tp-form-layout>
  </form>
{/if}
