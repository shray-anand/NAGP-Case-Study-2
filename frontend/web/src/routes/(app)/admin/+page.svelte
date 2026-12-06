<!--
  The administration index (FR-008; specs/002 US3, specs/005 US1): links to the three admin pages,
  each with what it is for. The (app)/admin guard lets only administrators in.
-->
<script lang="ts">
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { commonMessages } from '#lib/messages/common.ts';

  const areas = [
    { href: '/admin/teams', name: m.teams, text: m.teamsText },
    { href: '/admin/challenges', name: m.challenges, text: m.challengesText },
    { href: '/admin/users', name: m.users, text: m.usersText },
  ];
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.title)}</title>
</svelte:head>

<div class="tp-stack">
  <tp-page-header heading={m.title} lead={m.intro}></tp-page-header>

  <ul class="areas" aria-label={m.areas}>
    {#each areas as area (area.href)}
      <li>
        <a href={area.href}>{area.name}</a>
        <p>{area.text}</p>
      </li>
    {/each}
  </ul>

  <p class="tp-measure note">{m.changesNote}</p>
</div>

<style>
  .areas {
    display: grid;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .areas li {
    padding-block: var(--tp-space-4);
    border-block-start: 1px solid var(--tp-color-border);
  }

  .areas a {
    font-size: var(--tp-font-size-lg);
    font-weight: var(--tp-font-weight-medium);
  }

  .areas p,
  .note {
    margin: var(--tp-space-1) 0 0;
    color: var(--tp-color-text-muted);
  }
</style>
