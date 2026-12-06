<!--
  Challenge administration (FR-008; specs/005 US1): the create form, then every challenge, each
  deleted only after a tp-confirm-dialog. AdminChallengesState holds the form, list and delete.
-->
<script lang="ts">
  import { onMount } from 'svelte';
  import ChallengeAdminTable from '#lib/admin/components/ChallengeAdminTable.svelte';
  import ChallengeCreateForm from '#lib/admin/components/ChallengeCreateForm.svelte';
  import Pager from '#lib/core/components/Pager.svelte';
  import { adminMessages as m } from '#lib/messages/admin.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { AdminChallengesState } from '#lib/pages/admin-challenges-state.svelte.ts';

  const admin = new AdminChallengesState();
  onMount(() => void admin.load(1));
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.areaTitle(m.challengesTitle))}</title>
</svelte:head>

<div class="tp-stack">
  <nav aria-label={m.title}><a href="/admin">{m.title}</a></nav>
  <tp-page-header heading={m.challengesTitle}></tp-page-header>

  <tp-section heading={m.createChallenge}>
    <ChallengeCreateForm {admin} />
  </tp-section>

  <tp-section
    heading={m.allChallenges}
    state={admin.challenges.state}
    loadingText={m.loadingChallenges}
    unavailableText={admin.challenges.message ?? undefined}
    canRetry
    ontpRetry={() => void admin.load()}
  >
    <ChallengeAdminTable {admin} />
    {#if admin.lastPage > 1}
      <Pager
        label={m.challengePages}
        page={admin.page}
        last={admin.lastPage}
        summary={m.challengePageOf(admin.page, admin.lastPage, admin.challenges.value?.total ?? 0)}
        onturn={(by) => void admin.load(admin.page + by)}
      />
    {/if}
    <tp-empty-state slot="empty" message={m.noChallenges}></tp-empty-state>
  </tp-section>
</div>

<tp-confirm-dialog
  open={admin.pending !== null}
  heading={m.deleteQuestion(admin.pending?.name ?? '')}
  message={m.deleteDetail}
  confirmLabel={m.deleteConfirm}
  tone="danger"
  ontpConfirm={() => void admin.confirm()}
  ontpCancel={() => admin.cancel()}
></tp-confirm-dialog>
