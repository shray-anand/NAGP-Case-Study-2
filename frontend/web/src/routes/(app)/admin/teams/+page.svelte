<script lang="ts">
  import { onMount } from 'svelte';
  import { ApiProblem, GENERIC_ERROR, identityApi, type AdminTeamPage } from '#lib/api/client.ts';
  import ErrorSummary from '#lib/components/ErrorSummary.svelte';
  import FormField from '#lib/components/FormField.svelte';

  const PAGE_SIZE = 20;
  const labels = { name: 'Team name' };

  let pageNumber = $state(1);
  let teams = $state<AdminTeamPage | null>(null);
  let loadError = $state<string | null>(null);

  let name = $state('');
  let fieldErrors = $state<Record<string, string[]>>({});
  let formMessage = $state<string | null>(null);
  let created = $state<string | null>(null);
  let saving = $state(false);

  const lastPage = $derived(teams ? Math.max(1, Math.ceil(teams.total / teams.pageSize)) : 1);

  async function load(target: number) {
    loadError = null;
    try {
      teams = await identityApi.adminListTeams(target, PAGE_SIZE);
      pageNumber = target;
    } catch (error) {
      loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  }

  async function create(event: SubmitEvent) {
    event.preventDefault();
    if (saving) {
      return;
    }
    saving = true;
    fieldErrors = {};
    formMessage = null;
    created = null;
    try {
      const team = await identityApi.adminCreateTeam({ name });
      created = team.name;
      name = '';
      await load(pageNumber);
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 400) {
        fieldErrors = error.fieldErrors;
      } else if (error instanceof ApiProblem && error.status === 409) {
        // A duplicate name belongs to the name field.
        fieldErrors = { name: [error.detail] };
      } else {
        formMessage = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      saving = false;
    }
  }

  onMount(() => {
    void load(1);
  });
</script>

<svelte:head>
  <title>Teams · Administration · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/admin">Administration</a> / Teams</p>
<h1>Teams</h1>

<section class="panel" aria-labelledby="create-heading">
  <h2 id="create-heading">Create a team</h2>
  <ErrorSummary errors={fieldErrors} {labels} message={formMessage} />
  {#if created}
    <p class="success" role="status">Created “{created}”.</p>
  {/if}
  <form onsubmit={create} novalidate>
    <FormField id="name" label={labels.name} hint="1 to 60 characters. Names are unique, ignoring case." bind:value={name} errors={fieldErrors.name} required />
    <button type="submit" disabled={saving}>{saving ? 'Creating…' : 'Create team'}</button>
  </form>
</section>

<section aria-labelledby="list-heading">
  <h2 id="list-heading">All teams</h2>
  {#if loadError}
    <p class="error" role="alert">{loadError}</p>
  {:else if !teams}
    <p>Loading…</p>
  {:else}
    <table>
      <thead>
        <tr><th scope="col">Name</th><th scope="col">Active members</th><th scope="col">Created</th></tr>
      </thead>
      <tbody>
        {#each teams.items as team (team.id)}
          <tr>
            <td>{team.name}</td>
            <td>{team.memberCount}</td>
            <td>{new Date(team.createdAt).toLocaleDateString()}</td>
          </tr>
        {/each}
      </tbody>
    </table>
    <nav class="pager" aria-label="Team pages">
      <button type="button" disabled={pageNumber <= 1} onclick={() => load(pageNumber - 1)}>Previous</button>
      <span>Page {pageNumber} of {lastPage} · {teams.total} teams</span>
      <button type="button" disabled={pageNumber >= lastPage} onclick={() => load(pageNumber + 1)}>Next</button>
    </nav>
  {/if}
</section>

<style>
  .crumbs {
    margin: 0 0 var(--tp-space-2);
    color: var(--tp-color-text-muted);
  }

  .crumbs a {
    color: var(--tp-color-primary);
  }

  h1 {
    margin: 0 0 var(--tp-space-6);
    font-size: var(--tp-font-size-xl);
  }

  h2 {
    margin: 0 0 var(--tp-space-4);
    font-size: var(--tp-font-size-lg);
  }

  .panel {
    margin-block-end: var(--tp-space-8);
    padding: var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
  }

  button {
    padding: var(--tp-space-2) var(--tp-space-4);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    font: inherit;
    cursor: pointer;
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  .pager button {
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-primary);
  }

  .success {
    color: var(--tp-color-success);
    font-weight: var(--tp-font-weight-bold);
  }

  .error {
    color: var(--tp-color-danger);
  }

  table {
    inline-size: 100%;
    border-collapse: collapse;
    background: var(--tp-color-surface-raised);
  }

  th,
  td {
    padding: var(--tp-space-2) var(--tp-space-3);
    border-block-end: 1px solid var(--tp-color-border);
    text-align: start;
  }

  .pager {
    display: flex;
    align-items: center;
    gap: var(--tp-space-4);
    margin-block-start: var(--tp-space-4);
  }
</style>
