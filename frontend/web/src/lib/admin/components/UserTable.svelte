<!--
  One page of accounts (specs/002 US4): each row's role controls, with the managed team for a
  manager, and the status action. Saving asks for confirmation first; the row then shows the
  result or the service's reason.
-->
<script lang="ts">
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { ROLES } from '../constants.ts';
  import type { AdminUsersProps } from '../types.ts';

  let { users }: AdminUsersProps = $props();
  const teams = $derived(users.teams.value ?? []);
</script>

<div class="scroll">
  <table>
    <thead>
      <tr>
        <th scope="col">{m.name}</th>
        <th scope="col">{m.email}</th>
        <th scope="col">{m.team}</th>
        <th scope="col">{m.role}</th>
        <th scope="col">{m.status}</th>
      </tr>
    </thead>
    <tbody>
      {#each users.users.value?.items ?? [] as user (user.id)}
        {@const edit = users.edits[user.id]}
        {@const busy = users.busy === user.id}
        <tr>
          <td>{user.displayName}</td>
          <td>{user.email}</td>
          <td>{user.team.name}</td>
          <td>
            {#if edit}
              <div class="tp-cluster">
                <label class="tp-visually-hidden" for="role-{user.id}">{m.roleFor(user.displayName)}</label>
                <select id="role-{user.id}" bind:value={edit.role} disabled={busy}>
                  {#each ROLES as role (role)}
                    <option value={role}>{m.roleLabels[role]}</option>
                  {/each}
                </select>
                {#if edit.role === 'manager'}
                  <label class="tp-visually-hidden" for="managed-{user.id}">{m.managedTeamFor(user.displayName)}</label>
                  <select id="managed-{user.id}" bind:value={edit.managedTeamId} disabled={busy} required>
                    <option value="">{m.chooseManagedTeam}</option>
                    {#each teams as team (team.id)}
                      <option value={team.id}>{team.name}</option>
                    {/each}
                  </select>
                {/if}
                <tp-button size="sm">
                  <button type="button" disabled={busy} onclick={() => users.ask('role', user)}>{m.saveRole}</button>
                </tp-button>
              </div>
              {#if user.managedTeam}
                <p class="meta">{m.manages(user.managedTeam.name)}</p>
              {/if}
            {/if}
          </td>
          <td>
            <div class="tp-cluster">
              <span>{m.statusLabels[user.status]}</span>
              <tp-button size="sm" variant={user.status === 'active' ? 'danger' : 'secondary'}>
                <button type="button" disabled={busy} onclick={() => users.ask('status', user)}>
                  {user.status === 'active' ? m.deactivate : m.reactivate}
                </button>
              </tp-button>
            </div>
          </td>
        </tr>
        {#if users.rowErrors[user.id] || users.rowNotices[user.id]}
          <tr>
            <td colspan="5">
              {#if users.rowErrors[user.id]}
                <p class="error" role="alert">{users.rowErrors[user.id]}</p>
              {:else}
                <p class="notice" role="status">{users.rowNotices[user.id]}</p>
              {/if}
            </td>
          </tr>
        {/if}
      {/each}
    </tbody>
  </table>
</div>

<style>
  .scroll {
    overflow-x: auto;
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
    vertical-align: top;
  }

  th {
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-medium);
  }

  .meta,
  .error,
  .notice {
    margin: var(--tp-space-1) 0 0;
    font-size: var(--tp-font-size-sm);
  }

  .meta {
    color: var(--tp-color-text-muted);
  }

  .error {
    color: var(--tp-color-danger);
  }

  .notice {
    font-weight: var(--tp-font-weight-medium);
  }
</style>
