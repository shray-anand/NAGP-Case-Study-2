<!--
  The activity history's filters (specs/003 US4, FR-030): habit, activity type, status and the date
  range. They edit the HistoryState's filters, which the page writes to the URL.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
  import type { ActivityType, EntryStatus } from '#lib/api/types.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import { ENTRY_STATUSES } from '../constants.ts';
  import type { HistoryFilterFormProps } from '../types.ts';

  let { history }: HistoryFilterFormProps = $props();
</script>

<form class="tp-cluster filters" aria-label={m.filterHistory} onsubmit={(e) => e.preventDefault()}>
  <tp-form-field label={m.habit} controlId="history-habit">
    <select
      id="history-habit"
      value={history.filters.habit}
      onchange={(e) => history.change({ habit: e.currentTarget.value })}
    >
      <option value="">{m.allHabits}</option>
      {#each history.habits.value ?? [] as habit (habit.id)}
        <option value={habit.id}>{habit.name}</option>
      {/each}
    </select>
  </tp-form-field>
  <tp-form-field label={m.activityType} controlId="history-type">
    <select
      id="history-type"
      value={history.filters.type}
      onchange={(e) => history.change({ type: e.currentTarget.value as ActivityType | '' })}
    >
      <option value="">{m.allTypes}</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{activityTypeLabel(type)}</option>
      {/each}
    </select>
  </tp-form-field>
  <tp-form-field label={m.status} controlId="history-status">
    <select
      id="history-status"
      value={history.filters.status}
      onchange={(e) => history.change({ status: e.currentTarget.value as EntryStatus | '' })}
    >
      <option value="">{m.doneAndMissed}</option>
      {#each ENTRY_STATUSES as status (status)}
        <option value={status}>{m.entryStatusLabels[status]}</option>
      {/each}
    </select>
  </tp-form-field>
  <tp-form-field label={m.from} controlId="history-from">
    <input
      id="history-from"
      type="date"
      value={history.filters.from}
      onchange={(e) => history.change({ from: e.currentTarget.value })}
    />
  </tp-form-field>
  <tp-form-field label={m.to} controlId="history-to">
    <input
      id="history-to"
      type="date"
      value={history.filters.to}
      onchange={(e) => history.change({ to: e.currentTarget.value })}
    />
  </tp-form-field>
</form>

<style>
  .filters {
    align-items: flex-start;
  }
</style>
