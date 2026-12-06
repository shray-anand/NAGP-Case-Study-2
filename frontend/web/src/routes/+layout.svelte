<!--
  The root layout: the tokens and the element defaults, once, then the app shell around every page
  (R8, R10).
-->
<script lang="ts">
  import '@teampulse/ui-components/tokens.css';
  import '@teampulse/ui-components/foundation.css';
  import AppShell from '#lib/navigation/components/AppShell.svelte';
  import type { AppShellProps } from '#lib/navigation/types.ts';

  let { children }: AppShellProps = $props();
</script>

<AppShell {children} />
