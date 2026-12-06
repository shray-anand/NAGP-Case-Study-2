<!--
  Every challenge, for administrators (specs/005 US1, FR-003): its type, dates, target and status,
  and a delete button that asks first. A refused delete says why in the row.
-->
<script lang="ts">
  import { activityTypeLabel } from '#lib/habits/activity-types.ts';
  import { challengeMessages } from '#lib/messages/challenges.ts';
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import type { AdminChallengesProps } from '../types.ts';

  let { admin }: AdminChallengesProps = $props();
</script>

<div class="scroll">
  <table>
    <thead>
      <tr>
        <th scope="col">{m.name}</th>
        <th scope="col">{m.challengeLabels.activityType}</th>
        <th scope="col">{m.dates}</th>
        <th scope="col">{m.target}</th>
        <th scope="col">{m.status}</th>
        <th scope="col"><span class="tp-visually-hidden">{m.actions}</span></th>
      </tr>
    </thead>
    <tbody>
      {#each admin.challenges.value?.items ?? [] as challenge (challenge.id)}
        <tr>
          <td>{challenge.name}</td>
          <td>{activityTypeLabel(challenge.activityType)}</td>
          <td>{m.dateRange(challenge.startDate, challenge.endDate)}</td>
          <td>{challengeMessages.dayCount(challenge.target)}</td>
          <td>{challengeMessages.statusLabels[challenge.status]}</td>
          <td>
            <tp-button size="sm" variant="danger">
              <button
                type="button"
                disabled={admin.deleting !== null}
                aria-label={m.deleteNamed(challenge.name)}
                onclick={() => admin.ask(challenge)}
              >
                {admin.deleting === challenge.id ? m.deleting : m.delete}
              </button>
            </tp-button>
            {#if admin.rowMessages[challenge.id]}
              <p class="row-message" role="status">{admin.rowMessages[challenge.id]}</p>
            {/if}
          </td>
        </tr>
      {/each}
    </tbody>
  </table>
</div>

<style>
  .scroll {
    overflow-x: auto;
  }

  table {
    inline-size: 100%;
    border-collapse: collapse;
  }

  th,
  td {
    padding: var(--tp-space-2) var(--tp-space-3);
    border-block-end: 1px solid var(--tp-color-border);
    text-align: start;
    vertical-align: top;
  }

  th {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-medium);
  }

  .row-message {
    margin: var(--tp-space-1) 0 0;
    font-size: var(--tp-font-size-sm);
  }
</style>
