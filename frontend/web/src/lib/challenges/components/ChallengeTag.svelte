<!--
  A challenge's status, or "Joined", as a small label on its status colours (specs/005 FR-025). The
  words are always shown, so colour is never the only signal.
-->
<script lang="ts">
  import { challengeMessages as m } from '#lib/messages/challenges.ts';
  import type { ChallengeTagProps } from '../types.ts';

  let { kind }: ChallengeTagProps = $props();
</script>

<span class="tag {kind}">{m.statusLabels[kind]}</span>

<style>
  .tag {
    padding: var(--tp-space-1) var(--tp-space-2);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-status-unlogged);
    color: var(--tp-color-status-unlogged-text);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-medium);
    line-height: var(--tp-font-line-height-tight);
  }

  .active {
    background: var(--tp-color-status-active);
    color: var(--tp-color-status-active-text);
  }

  .ended {
    background: var(--tp-color-status-archived);
    color: var(--tp-color-status-archived-text);
  }

  .joined {
    background: var(--tp-color-status-done);
    color: var(--tp-color-status-done-text);
  }
</style>
