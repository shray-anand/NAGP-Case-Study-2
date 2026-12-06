<!--
  Completing and archiving a habit from its page (specs/003 FR-016, FR-017), each confirmed in a
  tp-confirm-dialog first: completion is final, and archiving hides the habit from its team.
-->
<script lang="ts">
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import type { HabitDetailProps } from '../types.ts';

  let { detail }: HabitDetailProps = $props();
  const habit = $derived(detail.habit.value);
  const completing = $derived(detail.confirming === 'completed');
</script>

{#if habit}
  <div class="tp-cluster" role="group" aria-label={m.statusActions}>
    {#if habit.status === 'active'}
      <tp-button>
        <button type="button" disabled={detail.editor.saving} onclick={() => detail.ask('completed')}>
          {m.markCompleted}
        </button>
      </tp-button>
    {/if}
    <tp-button variant="danger">
      <button type="button" disabled={detail.editor.saving} onclick={() => detail.ask('archived')}>{m.archive}</button>
    </tp-button>
  </div>
  <tp-confirm-dialog
    open={detail.confirming !== null}
    heading={completing ? m.completeQuestion : m.archiveQuestion}
    message={completing ? m.completeDetail : m.archiveDetail}
    confirmLabel={completing ? m.completeConfirm : m.archiveConfirm}
    tone={completing ? 'default' : 'danger'}
    ontpConfirm={() => detail.confirm()}
    ontpCancel={() => detail.cancel()}
  ></tp-confirm-dialog>
{/if}
