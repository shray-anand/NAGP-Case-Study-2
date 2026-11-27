<script lang="ts">
  import '@teampulse/ui-components/tokens.css';
  import type { Snippet } from 'svelte';
  import { goto } from '$app/navigation';
  import { linksFor } from '#lib/navigation.ts';
  import { session } from '#lib/session.svelte.ts';

  let { children }: { children: Snippet } = $props();

  const signedIn = $derived(session.accessToken !== null);
  const links = $derived(linksFor(session.role));

  // US1-6: forget the session, then replace this history entry so Back can't return to it.
  async function signOut() {
    session.signOut();
    await goto('/signin', { replace: true });
  }
</script>

<div class="shell">
  <header class="header">
    <a class="brand" href="/">TeamPulse</a>
    {#if signedIn}
      <nav class="nav" aria-label="Main">
        <ul>
          {#each links as link (link.href)}
            <li><a href={link.href}>{link.label}</a></li>
          {/each}
        </ul>
      </nav>
      <div class="account">
        <span class="who">
          <span class="name">{session.displayName ?? 'Signed in'}</span>
          <span class="meta">{session.role}{#if session.teamName} · {session.teamName}{/if}</span>
        </span>
        <button type="button" class="sign-out" onclick={signOut}>Sign out</button>
      </div>
    {/if}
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
    flex-wrap: wrap;
    align-items: center;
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

  .nav {
    flex: 1;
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

  .account {
    display: flex;
    align-items: center;
    gap: var(--tp-space-3);
  }

  .who {
    display: grid;
    text-align: end;
  }

  .name {
    font-weight: var(--tp-font-weight-bold);
  }

  .meta {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
  }

  .sign-out {
    padding: var(--tp-space-1) var(--tp-space-3);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface);
    color: var(--tp-color-text);
    font: inherit;
    cursor: pointer;
  }

  .main {
    inline-size: 100%;
    max-inline-size: 64rem;
    margin: 0 auto;
    padding: var(--tp-space-8) var(--tp-space-6);
    box-sizing: border-box;
  }
</style>
