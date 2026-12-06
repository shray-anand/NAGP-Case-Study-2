<!--
  A habit list's filters (specs/003 FR-030): search, activity type and, for the member's own list,
  statuses. They edit the list state's filters, which the page writes to the URL.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
  import { MAX_SEARCH_LENGTH } from '#lib/core/constants.ts';
  import { HABIT_STATUSES } from '../constants.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import type { HabitFilterFormProps } from '../types.ts';

  let { list, label, onstatus }: HabitFilterFormProps = $props();
</script>

<form class="filters" aria-label={label} onsubmit={(e) => e.preventDefault()}>
  <div class="filter">
    <label for="habit-search">{m.search}</label>
    <input
      id="habit-search"
      type="search"
      maxlength={MAX_SEARCH_LENGTH}
      value={list.search}
      oninput={(e) => list.setSearch(e.currentTarget.value)}
    />
  </div>
  <div class="filter">
    <label for="habit-type">{m.activityType}</label>
    <select id="habit-type" value={list.filters.type} onchange={(e) => list.setType(e.currentTarget.value)}>
      <option value="">{m.allTypes}</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{activityTypeLabel(type)}</option>
      {/each}
    </select>
  </div>
  {#if onstatus}
    <fieldset class="filter">
      <legend>{m.status}</legend>
      <div class="tp-cluster">
        {#each HABIT_STATUSES as status (status)}
          <label class="check">
            <input
              type="checkbox"
              checked={list.filters.status?.includes(status) ?? false}
              onchange={(e) => onstatus(status, e.currentTarget.checked)}
            />
            {m.statusLabels[status]}
          </label>
        {/each}
      </div>
    </fieldset>
  {/if}
</form>

<style>
  .filters {
    display: flex;
    flex-wrap: wrap;
    align-items: flex-end;
    gap: var(--tp-space-4) var(--tp-space-6);
  }

  .filter {
    display: grid;
    gap: var(--tp-space-1);
    margin: 0;
    padding: 0;
    border: none;
  }

  legend,
  .filter > label {
    margin-block-end: var(--tp-space-1);
    padding: 0;
    font-weight: var(--tp-font-weight-medium);
  }

  .check {
    display: inline-flex;
    align-items: center;
    gap: var(--tp-space-2);
  }

  .check input {
    min-block-size: 0;
  }
</style>
