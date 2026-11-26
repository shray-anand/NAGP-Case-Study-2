<script lang="ts">
  import '@teampulse/ui-components/tokens.css';
  import type { Snippet } from 'svelte';

  let { children }: { children: Snippet } = $props();
</script>

<div class="shell">
  <header class="header">
    <a class="brand" href="/">TeamPulse</a>
    <!-- Role-based links (habits, challenges, analytics, admin) arrive with the slices that own them. -->
    <nav class="nav" aria-label="Main">
      <ul>
        <li><a href="/">Home</a></li>
      </ul>
    </nav>
  </header>

  <main class="main">
    {@render children()}
  </main>
</div>

<style>
  :global(body) {
    margin: 0;
    background: var(--tp-color-surface);
    color: var(--tp-color-text);
    font-family: var(--tp-font-family-base);
    font-size: var(--tp-font-size-md);
    font-weight: var(--tp-font-weight-regular);
    line-height: var(--tp-font-line-height-base);
  }

  .shell {
    min-block-size: 100vh;
    display: grid;
    grid-template-rows: auto 1fr;
  }

  .header {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: var(--tp-space-4);
    padding: var(--tp-space-3) var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border-block-end: 1px solid var(--tp-color-border);
    box-shadow: var(--tp-elevation-1);
  }

  .brand {
    color: var(--tp-color-primary);
    font-size: var(--tp-font-size-lg);
    font-weight: var(--tp-font-weight-bold);
    text-decoration: none;
  }

  .nav ul {
    display: flex;
    gap: var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .nav a {
    color: var(--tp-color-text);
    text-decoration: none;
    padding: var(--tp-space-1) var(--tp-space-2);
    border-radius: var(--tp-radius-sm);
  }

  .nav a:hover,
  .nav a:focus-visible {
    background: var(--tp-color-surface);
    text-decoration: underline;
  }

  .main {
    inline-size: 100%;
    max-inline-size: 64rem;
    margin: 0 auto;
    padding: var(--tp-space-8) var(--tp-space-6);
    box-sizing: border-box;
  }
</style>
