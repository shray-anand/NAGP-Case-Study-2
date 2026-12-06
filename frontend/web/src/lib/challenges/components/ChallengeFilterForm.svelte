<!--
  The challenge list's filters (specs/005 FR-025): statuses, activity type and a date range, with
  the range's error at the To field. They edit the ChallengeListState's filters.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { ACTIVITY_TYPES } from '#lib/habits/constants.ts';
  import type { ActivityType } from '#lib/api/types.ts';
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import { CHALLENGE_STATUSES } from '../constants.ts';
  import type { ChallengeFilterFormProps } from '../types.ts';

  let { list }: ChallengeFilterFormProps = $props();
</script>

<form class="tp-cluster filters" aria-label={m.filterChallenges} onsubmit={(e) => e.preventDefault()}>
  <fieldset class="statuses">
    <legend>{m.status}</legend>
    <div class="tp-cluster">
      {#each CHALLENGE_STATUSES as status (status)}
        <label class="check">
          <input
            type="checkbox"
            checked={list.filters.status.includes(status)}
            onchange={(e) => list.setStatus(status, e.currentTarget.checked)}
          />
          {m.statusLabels[status]}
        </label>
      {/each}
    </div>
  </fieldset>
  <tp-form-field label={m.activityType} controlId="challenge-type">
    <select
      id="challenge-type"
      value={list.filters.activityType}
      onchange={(e) => list.change({ activityType: e.currentTarget.value as ActivityType | '' })}
    >
      <option value="">{m.allTypes}</option>
      {#each ACTIVITY_TYPES as type (type)}
        <option value={type}>{activityTypeLabel(type)}</option>
      {/each}
    </select>
  </tp-form-field>
  <tp-form-field label={m.from} controlId="challenge-from">
    <input
      id="challenge-from"
      type="date"
      value={list.filters.from}
      onchange={(e) => list.change({ from: e.currentTarget.value })}
    />
  </tp-form-field>
  <tp-form-field label={m.to} controlId="challenge-to" error={list.rangeInvalid ? m.rangeError : null}>
    <input
      id="challenge-to"
      type="date"
      value={list.filters.to}
      onchange={(e) => list.change({ to: e.currentTarget.value })}
    />
  </tp-form-field>
</form>

<style>
  .filters {
    align-items: flex-start;
  }

  .statuses {
    margin: 0;
    padding: 0;
    border: none;
  }

  legend {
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
