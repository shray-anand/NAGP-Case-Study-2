<!--
  A list's previous and next buttons with where the list is (specs/003 FR-030). Shown only when
  the list has more than one page.
-->
<script lang="ts">
  import { commonMessages as m } from '#lib/messages/common.ts';
  import type { PagerProps } from '../types.ts';

  let { label, page, last, summary, onturn }: PagerProps = $props();
</script>

{#if last > 1}
  <nav class="tp-cluster" aria-label={label}>
    <tp-button size="sm">
      <button type="button" disabled={page <= 1} onclick={() => onturn(-1)}>{m.previous}</button>
    </tp-button>
    <span class="tp-numeric">{summary}</span>
    <tp-button size="sm">
      <button type="button" disabled={page >= last} onclick={() => onturn(1)}>{m.next}</button>
    </tp-button>
  </nav>
{/if}
