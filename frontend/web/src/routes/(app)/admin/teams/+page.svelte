<!--
  Team administration (FR-008; specs/002 US2): the create form, then every team with its active
  member count. AdminTeamsState holds the list and the form.
-->
<script lang="ts">
  import { onMount } from 'svelte';
  import { toIsoDate } from '#lib/core/dates.ts';
  import Pager from '#lib/core/components/Pager.svelte';
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { AdminTeamsState } from '#lib/pages/admin-teams-state.svelte.ts';

  const admin = new AdminTeamsState();
  onMount(() => void admin.load(1));

  function submit(event: SubmitEvent): void {
    event.preventDefault();
    void admin.create();
  }
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.areaTitle(m.teamsTitle))}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.title}><a href="/admin">{m.title}</a></nav>
  <tp-page-header heading={m.teamsTitle}></tp-page-header>

  <tp-section heading={m.createTeam}>
    <form onsubmit={submit} novalidate>
      <tp-form-layout message={admin.message} errors={admin.errors}>
        {#if admin.created}
          <p class="created" role="status">{m.createdName(admin.created)}</p>
        {/if}
        <tp-form-field label={m.teamName} controlId="name" hint={m.teamNameHint} error={admin.nameError} required>
          <input id="name" bind:value={admin.name} required />
        </tp-form-field>
        <tp-button slot="actions" variant="primary">
          <button type="submit" disabled={admin.saving}>{admin.saving ? m.creating : m.createTeamButton}</button>
        </tp-button>
      </tp-form-layout>
    </form>
  </tp-section>

  <tp-section
    heading={m.allTeamsHeading}
    state={admin.teams.state}
    loadingText={m.loadingTeams}
    unavailableText={admin.teams.message ?? undefined}
    canRetry
    ontpRetry={() => void admin.load()}
  >
    <table>
      <thead>
        <tr><th scope="col">{m.name}</th><th scope="col">{m.activeMembers}</th><th scope="col">{m.created}</th></tr>
      </thead>
      <tbody>
        {#each admin.teams.value?.items ?? [] as team (team.id)}
          <tr>
            <td>{team.name}</td>
            <td class="tp-numeric">{team.memberCount}</td>
            <td>{toIsoDate(new Date(team.createdAt))}</td>
          </tr>
        {/each}
      </tbody>
    </table>
    <Pager
      label={m.teamPages}
      page={admin.page}
      last={admin.lastPage}
      summary={m.teamPageOf(admin.page, admin.lastPage, admin.teams.value?.total ?? 0)}
      onturn={(by) => void admin.load(admin.page + by)}
    />
    <tp-empty-state slot="empty" message={m.noTeams}></tp-empty-state>
  </tp-section>
</div>

<style>
  .created {
    margin: 0;
    font-weight: var(--tp-font-weight-medium);
  }

  table {
    inline-size: 100%;
    border-collapse: collapse;
  }

  th,
  td {
    padding: var(--tp-space-2) var(--tp-space-3);
    border-block-end: 1px solid var(--tp-color-border);
    text-align: start;
  }

  th {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-medium);
  }
</style>
