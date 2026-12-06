<!--
  An area's "couldn't load" line with a Retry button (FR-024), for areas whose parts keep showing
  their own state, such as the analytics charts.
-->
<script lang="ts">
  import { commonMessages as m } from '#lib/messages/common.ts';
  import type { AreaRetryProps } from '../types.ts';

  let { text, onretry }: AreaRetryProps = $props();
</script>

<div class="tp-cluster retry" role="status">
  <p>{text}</p>
  <tp-button size="sm"><button type="button" onclick={onretry}>{m.retry}</button></tp-button>
</div>

<style>
  .retry {
    color: var(--tp-color-text-muted);
  }

  p {
    margin: 0;
  }
</style>
