<!--
  A new habit (specs/003 contracts/web-routes.md, FR-036): the shared habit fields and the activity
  type, fixed once created. NewHabitForm holds the fields and the create; this page goes to the
  new habit.
-->
<script lang="ts">
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
  import { fieldError } from '#lib/core/forms.ts';
  import HabitFields from '#lib/habits/components/HabitFields.svelte';
  import { commonMessages } from '#lib/messages/common.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { NewHabitForm } from '#lib/pages/new-habit-form.svelte.ts';

  const form = new NewHabitForm(page.url.searchParams.get('activityType'));

  async function submit(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    const habit = await form.submit();
    if (habit) {
      await goto(`/habits/${habit.id}`);
    }
  }
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.newHabit)}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.listTitle}><a href="/habits">{m.listTitle}</a></nav>
  <tp-page-header heading={m.newHabit}></tp-page-header>

  <form class="tp-measure" onsubmit={submit} novalidate>
    <tp-form-layout message={form.message} errors={form.errors}>
      <HabitFields fields={form}>
        {#snippet activityType()}
          <tp-form-field
            label={m.activityType}
            controlId="activityType"
            hint={m.activityTypeHint}
            error={fieldError(form.fieldErrors, 'activityType')}
            required
          >
            <select id="activityType" bind:value={form.activityType} required>
              <option value="" disabled>{m.chooseType}</option>
              {#each ACTIVITY_TYPES as type (type)}
                <option value={type}>{activityTypeLabel(type)}</option>
              {/each}
            </select>
          </tp-form-field>
        {/snippet}
      </HabitFields>
      <tp-button slot="actions" variant="primary">
        <button type="submit" disabled={form.saving}>{form.saving ? m.creating : m.createHabit}</button>
      </tp-button>
    </tp-form-layout>
  </form>
</div>
