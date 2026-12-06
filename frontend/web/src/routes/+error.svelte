<!--
  The error page (FR-007, FR-008): what happened and the way home, for a missing page or any other
  failure.
-->
<script lang="ts">
  import { page } from '$app/state';
  import { HTTP_STATUS } from '#lib/core/constants.ts';
  import { commonMessages as m } from '#lib/messages/common.ts';

  const notFound = $derived(page.status === HTTP_STATUS.notFound);
  const title = $derived(notFound ? m.notFoundTitle : m.errorTitle);
</script>

<svelte:head>
  <title>{m.pageTitle(title)}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={title}></tp-page-header>
  <tp-empty-state message={notFound ? m.notFoundText : m.errorText}>
    <a slot="action" href="/">{m.goHome}</a>
  </tp-empty-state>
</div>
