<script lang="ts">
  import { onMount } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { ApiProblem, GENERIC_ERROR, identityApi, type AdminUser, type AdminUserPage, type Role } from '#lib/api/client.ts';
  import { allTeams, type TeamRef } from '#lib/teams.ts';

  const PAGE_SIZE = 20;
  const ROLES: Role[] = ['employee', 'manager', 'admin'];

  interface Filters {
    teamId: string;
    role: string;
    status: string;
    page: number;
  }

  interface RowEdit {
    role: Role;
    managedTeamId: string;
  }

  // The URL query is the source of truth for the filters (system design section 8), so a filtered
  // view can be bookmarked, shared and restored with Back.
  const filters = $derived.by<Filters>(() => {
    const query = page.url.searchParams;
    const pageNumber = Number.parseInt(query.get('page') ?? '1', 10);
    return {
      teamId: query.get('teamId') ?? '',
      role: query.get('role') ?? '',
      status: query.get('status') ?? '',
      page: Number.isFinite(pageNumber) && pageNumber > 0 ? pageNumber : 1,
    };
  });

  let teams = $state<TeamRef[]>([]);
  let users = $state<AdminUserPage | null>(null);
  let loadError = $state<string | null>(null);
  let edits = $state<Record<string, RowEdit>>({});
  let rowErrors = $state<Record<string, string>>({});
  let rowNotices = $state<Record<string, string>>({});
  let busy = $state<string | null>(null);

  const lastPage = $derived(users ? Math.max(1, Math.ceil(users.total / users.pageSize)) : 1);

  onMount(async () => {
    try {
      teams = await allTeams();
    } catch {
      // The filters still work by URL; the team names just aren't listed.
    }
  });

  // Reload whenever the query changes.
  $effect(() => {
    const current = filters;
    void loadUsers(current);
  });

  async function loadUsers(current: Filters) {
    loadError = null;
    try {
      const result = await identityApi.adminListUsers({
        teamId: current.teamId || undefined,
        role: current.role || undefined,
        status: current.status || undefined,
        page: current.page,
        pageSize: PAGE_SIZE,
      });
      users = result;
      edits = Object.fromEntries(result.items.map((u) => [u.id, { role: u.role, managedTeamId: u.managedTeam?.id ?? '' }]));
      rowErrors = {};
    } catch (error) {
      loadError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  }

  function applyFilter(changes: Partial<Filters>) {
    const next = { ...filters, page: 1, ...changes };
    const query = new URLSearchParams();
    if (next.teamId) query.set('teamId', next.teamId);
    if (next.role) query.set('role', next.role);
    if (next.status) query.set('status', next.status);
    if (next.page > 1) query.set('page', String(next.page));
    const search = query.toString();
    void goto(search ? `/admin/users?${search}` : '/admin/users', { replace: true, reset: false });
  }

  function replaceRow(updated: AdminUser) {
    if (users) {
      users = { ...users, items: users.items.map((u) => (u.id === updated.id ? updated : u)) };
    }
    edits[updated.id] = { role: updated.role, managedTeamId: updated.managedTeam?.id ?? '' };
  }

  async function change(user: AdminUser, action: () => Promise<AdminUser>, done: string) {
    busy = user.id;
    rowErrors[user.id] = '';
    rowNotices[user.id] = '';
    try {
      replaceRow(await action());
      rowNotices[user.id] = done;
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 400) {
        rowErrors[user.id] = Object.values(error.fieldErrors).flat().join(' ') || error.detail;
      } else {
        rowErrors[user.id] = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      busy = null;
    }
  }

  function saveRole(user: AdminUser) {
    const edit = edits[user.id]!;
    return change(
      user,
      () =>
        identityApi.adminSetRole(user.id, {
          role: edit.role,
          managedTeamId: edit.role === 'manager' ? edit.managedTeamId || null : null,
        }),
      'Saved. Applies at their next sign-in.',
    );
  }

  function toggleStatus(user: AdminUser) {
    const status = user.status === 'active' ? 'deactivated' : 'active';
    return change(user, () => identityApi.adminSetStatus(user.id, { status }), status === 'active' ? 'Reactivated.' : 'Deactivated.');
  }
</script>

<svelte:head>
  <title>Users · Administration · TeamPulse</title>
</svelte:head>

<p class="crumbs"><a href="/admin">Administration</a> / Users</p>
<h1>Users</h1>
<p class="note">
  Role and status changes apply at the user's next sign-in, within 60 minutes. Sessions issued before a
  change keep working until they expire.
</p>

<form class="filters" aria-label="Filters" onsubmit={(e) => e.preventDefault()}>
  <div class="filter">
    <label for="filter-team">Team</label>
    <select id="filter-team" value={filters.teamId} onchange={(e) => applyFilter({ teamId: e.currentTarget.value })}>
      <option value="">All teams</option>
      {#each teams as team (team.id)}
        <option value={team.id}>{team.name}</option>
      {/each}
      {#if filters.teamId && !teams.some((t) => t.id === filters.teamId)}
        <option value={filters.teamId}>Selected team</option>
      {/if}
    </select>
  </div>
  <div class="filter">
    <label for="filter-role">Role</label>
    <select id="filter-role" value={filters.role} onchange={(e) => applyFilter({ role: e.currentTarget.value })}>
      <option value="">All roles</option>
      {#each ROLES as role (role)}
        <option value={role}>{role}</option>
      {/each}
    </select>
  </div>
  <div class="filter">
    <label for="filter-status">Status</label>
    <select id="filter-status" value={filters.status} onchange={(e) => applyFilter({ status: e.currentTarget.value })}>
      <option value="">Any status</option>
      <option value="active">active</option>
      <option value="deactivated">deactivated</option>
    </select>
  </div>
</form>

{#if loadError}
  <p class="error" role="alert">{loadError}</p>
{:else if !users}
  <p>Loading…</p>
{:else if users.items.length === 0}
  <p>No accounts match these filters.</p>
{:else}
  <table>
    <thead>
      <tr>
        <th scope="col">Name</th>
        <th scope="col">Email</th>
        <th scope="col">Team</th>
        <th scope="col">Role</th>
        <th scope="col">Status</th>
      </tr>
    </thead>
    <tbody>
      {#each users.items as user (user.id)}
        {@const edit = edits[user.id]}
        <tr>
          <td>{user.displayName}</td>
          <td>{user.email}</td>
          <td>{user.team.name}</td>
          <td>
            {#if edit}
              <div class="role">
                <label class="visually-hidden" for="role-{user.id}">Role for {user.displayName}</label>
                <select id="role-{user.id}" bind:value={edit.role} disabled={busy === user.id}>
                  {#each ROLES as role (role)}
                    <option value={role}>{role}</option>
                  {/each}
                </select>
                {#if edit.role === 'manager'}
                  <label class="visually-hidden" for="managed-{user.id}">Team {user.displayName} manages</label>
                  <select id="managed-{user.id}" bind:value={edit.managedTeamId} disabled={busy === user.id} required>
                    <option value="">Choose the managed team</option>
                    {#each teams as team (team.id)}
                      <option value={team.id}>{team.name}</option>
                    {/each}
                  </select>
                {/if}
                <button type="button" onclick={() => saveRole(user)} disabled={busy === user.id}>Save role</button>
              </div>
              {#if user.managedTeam}
                <p class="meta">Manages {user.managedTeam.name}</p>
              {/if}
            {/if}
          </td>
          <td>
            <span class="status">{user.status}</span>
            <button type="button" class="secondary" onclick={() => toggleStatus(user)} disabled={busy === user.id}>
              {user.status === 'active' ? 'Deactivate' : 'Reactivate'}
            </button>
          </td>
        </tr>
        {#if rowErrors[user.id] || rowNotices[user.id]}
          <tr class="row-message">
            <td colspan="5">
              {#if rowErrors[user.id]}
                <p class="error" role="alert">{rowErrors[user.id]}</p>
              {:else}
                <p class="success" role="status">{rowNotices[user.id]}</p>
              {/if}
            </td>
          </tr>
        {/if}
      {/each}
    </tbody>
  </table>
  <nav class="pager" aria-label="User pages">
    <button type="button" class="secondary" disabled={filters.page <= 1} onclick={() => applyFilter({ page: filters.page - 1 })}>Previous</button>
    <span>Page {filters.page} of {lastPage} · {users.total} accounts</span>
    <button type="button" class="secondary" disabled={filters.page >= lastPage} onclick={() => applyFilter({ page: filters.page + 1 })}>Next</button>
  </nav>
{/if}

<style>
  .crumbs {
    margin: 0 0 var(--tp-space-2);
    color: var(--tp-color-text-muted);
  }

  .crumbs a {
    color: var(--tp-color-primary);
  }

  h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .note,
  .meta {
    margin: 0 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  .meta {
    margin: var(--tp-space-1) 0 0;
    font-size: var(--tp-font-size-sm);
  }

  .filters {
    display: flex;
    flex-wrap: wrap;
    gap: var(--tp-space-4);
    margin-block-end: var(--tp-space-6);
  }

  .filter {
    display: grid;
    gap: var(--tp-space-1);
  }

  .filter label {
    font-weight: var(--tp-font-weight-bold);
  }

  select {
    padding: var(--tp-space-1) var(--tp-space-2);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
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
    vertical-align: top;
  }

  .role {
    display: flex;
    flex-wrap: wrap;
    gap: var(--tp-space-2);
  }

  button {
    padding: var(--tp-space-1) var(--tp-space-3);
    border: 1px solid var(--tp-color-primary);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    font: inherit;
    cursor: pointer;
  }

  button.secondary {
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-primary);
  }

  button:disabled {
    opacity: 0.6;
    cursor: default;
  }

  .status {
    display: block;
    margin-block-end: var(--tp-space-1);
  }

  .row-message p {
    margin: 0;
  }

  .error {
    color: var(--tp-color-danger);
    font-weight: var(--tp-font-weight-bold);
  }

  .success {
    color: var(--tp-color-success);
  }

  .pager {
    display: flex;
    align-items: center;
    gap: var(--tp-space-4);
    margin-block-start: var(--tp-space-4);
  }

  .visually-hidden {
    position: absolute;
    inline-size: 1px;
    block-size: 1px;
    overflow: hidden;
    clip-path: inset(50%);
    white-space: nowrap;
  }
</style>
