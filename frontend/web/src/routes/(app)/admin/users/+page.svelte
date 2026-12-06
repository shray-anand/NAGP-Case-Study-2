<!--
  User administration (FR-008; specs/002 US4): filters in the URL, one page of accounts with role
  and status changes, each confirmed in a tp-confirm-dialog first. AdminUsersState holds the loads.
-->
<script lang="ts">
  import { onMount, untrack } from 'svelte';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import UserFilterForm from '#lib/admin/components/UserFilterForm.svelte';
  import UserTable from '#lib/admin/components/UserTable.svelte';
  import Pager from '#lib/core/components/Pager.svelte';
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { AdminUsersState } from '#lib/pages/admin-users-state.svelte.ts';

  const users = new AdminUsersState(page.url.searchParams);
  onMount(() => void users.loadTeams());

  // The URL is the source of truth: every filter change is written back, then the list reloads.
  $effect(() => {
    const target = users.url;
    if (target !== untrack(() => page.url.pathname + page.url.search)) {
      void goto(target, { replace: true, reset: false });
    }
    untrack(() => void users.load());
  });

  const pending = $derived(users.pending);
  const name = $derived(pending?.user.displayName ?? '');
  const editedRole = $derived(pending ? users.edits[pending.user.id]?.role : undefined);
  const deactivating = $derived(pending?.kind === 'status' && pending.user.status === 'active');
  const dialog = $derived.by(() => {
    if (pending?.kind === 'role') {
      const role = editedRole ? m.roleLabels[editedRole] : '';
      return { heading: m.roleQuestion(name), message: m.roleDetail(name, role), confirm: m.changeRole };
    }
    return deactivating
      ? { heading: m.deactivateQuestion(name), message: m.deactivateDetail, confirm: m.deactivateConfirm }
      : { heading: m.reactivateQuestion(name), message: m.reactivateDetail, confirm: m.reactivateConfirm };
  });
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.areaTitle(m.usersTitle))}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.title}><a href="/admin">{m.title}</a></nav>
  <tp-page-header heading={m.usersTitle} lead={m.changesNote}></tp-page-header>

  <UserFilterForm {users} />

  <tp-section
    heading={m.usersTitle}
    state={users.users.state}
    loadingText={m.loadingUsers}
    unavailableText={users.users.message ?? undefined}
    canRetry
    ontpRetry={() => void users.load()}
  >
    <UserTable {users} />
    <Pager
      label={m.userPages}
      page={users.filters.page}
      last={users.lastPage}
      summary={m.pageOf(users.filters.page, users.lastPage, users.users.value?.total ?? 0)}
      onturn={(by) => users.turn(by)}
    />
    <tp-empty-state slot="empty" message={m.noUsers}></tp-empty-state>
  </tp-section>
</div>

<tp-confirm-dialog
  open={pending !== null}
  heading={dialog.heading}
  message={dialog.message}
  confirmLabel={dialog.confirm}
  tone={deactivating ? 'danger' : 'default'}
  ontpConfirm={() => void users.confirm()}
  ontpCancel={() => users.cancel()}
></tp-confirm-dialog>
