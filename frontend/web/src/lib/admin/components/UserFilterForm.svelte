<!--
  /admin/users' filters (specs/002 US4): team, role and status, each a select whose change goes to
  the URL. A team in the URL that isn't listed shows as "Selected team".
-->
<script lang="ts">
  import type { AccountStatus, Role } from '#lib/api/types.ts';
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { ACCOUNT_STATUSES, ROLES } from '../constants.ts';
  import type { AdminUsersProps } from '../types.ts';

  let { users }: AdminUsersProps = $props();
  const teams = $derived(users.teams.value ?? []);
  const unlisted = $derived(users.filters.teamId !== '' && !teams.some((t) => t.id === users.filters.teamId));
</script>

<form class="tp-cluster" aria-label={m.filterUsers} onsubmit={(e) => e.preventDefault()}>
  <tp-form-field label={m.team} controlId="filter-team">
    <select
      id="filter-team"
      value={users.filters.teamId}
      onchange={(e) => users.change({ teamId: e.currentTarget.value })}
    >
      <option value="">{m.allTeams}</option>
      {#each teams as team (team.id)}
        <option value={team.id}>{team.name}</option>
      {/each}
      {#if unlisted}
        <option value={users.filters.teamId}>{m.selectedTeam}</option>
      {/if}
    </select>
  </tp-form-field>
  <tp-form-field label={m.role} controlId="filter-role">
    <select
      id="filter-role"
      value={users.filters.role}
      onchange={(e) => users.change({ role: e.currentTarget.value as Role | '' })}
    >
      <option value="">{m.allRoles}</option>
      {#each ROLES as role (role)}
        <option value={role}>{m.roleLabels[role]}</option>
      {/each}
    </select>
  </tp-form-field>
  <tp-form-field label={m.status} controlId="filter-status">
    <select
      id="filter-status"
      value={users.filters.status}
      onchange={(e) => users.change({ status: e.currentTarget.value as AccountStatus | '' })}
    >
      <option value="">{m.anyStatus}</option>
      {#each ACCOUNT_STATUSES as status (status)}
        <option value={status}>{m.statusLabels[status]}</option>
      {/each}
    </select>
  </tp-form-field>
</form>
