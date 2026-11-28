<!--
  Done / Missed for one day of one habit (specs/003-habits-activity-logging contracts/web-routes.md).
  Waits for the response and reports the stored entry; there's no optimistic update (research R13).
  A 503 keeps the previous status and offers Retry (FR-031). A 409 shows the problem's detail and
  tells the page, which reloads the habit.
-->
<script lang="ts">
  import { ApiProblem, GENERIC_ERROR, trackingApi, type ActivityEntry, type EntryStatus } from '#lib/api/client.ts';

  interface Props {
    habitId: string;
    day: string;
    /** What the buttons log, for screen readers: "Drink water, Today". */
    label: string;
    current: EntryStatus | null;
    onlogged: (entry: ActivityEntry) => void;
    onconflict?: (detail: string) => void;
  }

  let { habitId, day, label, current, onlogged, onconflict }: Props = $props();

  /** Shown when the service couldn't be reached and nothing was saved. */
  const UNAVAILABLE = "Couldn't save. Try again.";

  let busy = $state(false);
  let message = $state<string | null>(null);
  let retryStatus = $state<EntryStatus | null>(null);

  async function log(status: EntryStatus) {
    busy = true;
    message = null;
    retryStatus = null;
    try {
      onlogged(await trackingApi.logActivity(habitId, day, { status }));
    } catch (error) {
      if (error instanceof ApiProblem && error.isUnavailable) {
        message = UNAVAILABLE;
        retryStatus = status;
      } else if (error instanceof ApiProblem && error.status === 409) {
        message = error.detail;
        onconflict?.(error.detail);
      } else {
        message = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      busy = false;
    }
  }
</script>

<div class="day-log">
  <div class="buttons" role="group" aria-label="Log {label}">
    <button type="button" class="done" aria-pressed={current === 'done'} disabled={busy} onclick={() => log('done')}>Done</button>
    <button type="button" class="missed" aria-pressed={current === 'missed'} disabled={busy} onclick={() => log('missed')}>Missed</button>
  </div>
  {#if message}
    <p class="message" role="alert">
      {message}
      {#if retryStatus}
        <button type="button" class="retry" disabled={busy} onclick={() => log(retryStatus!)}>Retry</button>
      {/if}
    </p>
  {/if}
</div>

<style>
  .day-log {
    display: grid;
    gap: var(--tp-space-1);
  }

  .buttons {
    display: flex;
    gap: var(--tp-space-2);
  }

  button {
    padding: var(--tp-space-1) var(--tp-space-3);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface);
    color: var(--tp-color-primary);
    font: inherit;
    cursor: pointer;
  }

  button[aria-pressed='true'] {
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  .message {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--tp-space-2);
    margin: 0;
    color: var(--tp-color-danger);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
