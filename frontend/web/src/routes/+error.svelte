<script lang="ts">
  import { page } from '$app/state';
</script>

<svelte:head>
  <title>{page.status === 404 ? 'Page not found' : 'Something went wrong'} · TeamPulse</title>
</svelte:head>

<section class="error">
  {#if page.status === 404}
    <h1>Page not found</h1>
    <p>There is no page at this address. It may have moved, or the link may be wrong.</p>
  {:else}
    <h1>Something went wrong</h1>
    <p>The page couldn't be loaded. Try again in a moment.</p>
  {/if}
  <a href="/">Go to the home page</a>
</section>

<style>
  .error h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .error p {
    margin: 0 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  .error a {
    color: var(--tp-color-primary);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
