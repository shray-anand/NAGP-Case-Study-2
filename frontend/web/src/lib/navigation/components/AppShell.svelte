<!--
  The app shell (research R10, US4-3, US1-6, US1-8): the brand, the role's navigation, which
  collapses behind a Menu disclosure below 40rem, the account and sign out, then the page.
-->
<script lang="ts">
  import { goto } from '$app/navigation';
  import { commonMessages as m } from '#lib/messages/common.ts';
  import { session } from '#lib/session/session.svelte.ts';
  import { NAV_LIST_ID } from '../constants.ts';
  import { linksFor } from '../links.ts';
  import type { AppShellProps } from '../types.ts';

  let { children }: AppShellProps = $props();

  const signedIn = $derived(session.accessToken !== null);
  const links = $derived(linksFor(session.role));
  let menuOpen = $state(false);

  // US1-6: forget the session, then replace this history entry so Back can't return to it.
  async function signOut(): Promise<void> {
    menuOpen = false;
    session.signOut();
    await goto('/signin', { replace: true });
  }
</script>

<header class="header">
  <div class="bar">
    <a class="brand" href="/">{m.appName}</a>
    {#if signedIn}
      <button
        type="button"
        class="menu"
        aria-expanded={menuOpen}
        aria-controls={NAV_LIST_ID}
        onclick={() => (menuOpen = !menuOpen)}
      >
        {m.menu}
      </button>
      <nav class="nav" aria-label={m.mainNav}>
        <ul id={NAV_LIST_ID} class="links" class:open={menuOpen}>
          {#each links as link (link.href)}
            <li><a href={link.href} onclick={() => (menuOpen = false)}>{link.label}</a></li>
          {/each}
        </ul>
      </nav>
      <div class="account">
        <span class="who">
          <span class="name">{session.displayName ?? m.signedIn}</span>
          <span class="meta">{m.accountMeta(session.role ?? '', session.teamName)}</span>
        </span>
        <tp-button variant="quiet" size="sm">
          <button type="button" onclick={signOut}>{m.signOut}</button>
        </tp-button>
      </div>
    {/if}
  </div>
</header>

<main class="tp-page">
  {@render children()}
</main>

<style>
  .header {
    border-block-end: var(--tp-size-hairline) solid var(--tp-color-border);
  }

  .bar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--tp-space-2) var(--tp-space-6);
    max-inline-size: var(--tp-size-page-max);
    margin-inline: auto;
    padding: var(--tp-space-3) var(--tp-space-4);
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

  .links {
    display: flex;
    flex-wrap: wrap;
    gap: var(--tp-space-1) var(--tp-space-4);
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .links a {
    display: inline-block;
    padding-block: var(--tp-space-2);
    color: var(--tp-color-text);
    font-weight: var(--tp-font-weight-medium);
    text-decoration: none;
  }

  .links a:hover {
    text-decoration: underline;
  }

  .menu {
    display: none;
    min-block-size: var(--tp-size-ribbon-day);
    padding: var(--tp-space-2) var(--tp-space-4);
    border: var(--tp-size-hairline) solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-primary);
    font-weight: var(--tp-font-weight-medium);
    cursor: pointer;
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
    font-weight: var(--tp-font-weight-medium);
  }

  .meta {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
  }

  /* R10: below 40rem (--tp-size-nav-collapse) the links fold behind the Menu button. */
  @media (max-width: 40rem) {
    .bar {
      justify-content: space-between;
    }

    .menu {
      display: inline-block;
    }

    .nav {
      flex-basis: 100%;
      order: 1;
    }

    .links {
      display: none;
      flex-direction: column;
    }

    .links.open {
      display: flex;
    }

    .account {
      flex-basis: 100%;
      justify-content: space-between;
    }

    .who {
      text-align: start;
    }
  }
</style>
