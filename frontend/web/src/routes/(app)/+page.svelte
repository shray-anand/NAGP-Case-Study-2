<script lang="ts">
  import { onMount } from 'svelte';
  import { ApiProblem, GENERIC_ERROR, identityApi, type Account } from '#lib/api/client.ts';
  import { session } from '#lib/session.svelte.ts';

  let account = $state<Account | null>(null);
  let accountError = $state<string | null>(null);

  // US5: the caller's own account, read fresh from GET /me (FR-026).
  onMount(async () => {
    try {
      account = await identityApi.me();
      session.setProfile(account);
    } catch (error) {
      // A 401 has already sent the user to sign in.
      accountError = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  });
</script>

<svelte:head>
  <title>TeamPulse</title>
</svelte:head>

<section class="intro">
  <h1>Welcome{session.displayName ? `, ${session.displayName}` : ''}</h1>
  <p>
    Signed in as <strong>{session.role}</strong>{#if session.teamName} in <strong>{session.teamName}</strong>{/if}.
    Build healthy habits and take on team challenges together. Your personal data stays yours: managers
    only ever see team-level trends.
  </p>
</section>

<div class="cards">
  <section class="card account" aria-labelledby="account-heading">
    <h2 id="account-heading">Your account</h2>
    {#if account}
      <dl>
        <dt>Display name</dt>
        <dd>{account.displayName}</dd>
        <dt>Email address</dt>
        <dd>{account.email}</dd>
        <dt>Role</dt>
        <dd>{account.role}</dd>
        <dt>Team</dt>
        <dd>{account.team.name}</dd>
        {#if account.managedTeam}
          <dt>Manages</dt>
          <dd>{account.managedTeam.name}</dd>
        {/if}
      </dl>
    {:else if accountError}
      <p class="error" role="alert">{accountError}</p>
    {:else}
      <p>Loading…</p>
    {/if}
  </section>

  <section class="card goal" aria-labelledby="goal-heading">
    <tp-progress-ring value={0} label="Weekly goal progress" size="md"></tp-progress-ring>
    <div>
      <h2 id="goal-heading">Weekly goal</h2>
      <p>No activities logged yet. Habits and activity tracking arrive in the next release.</p>
    </div>
  </section>
</div>

<style>
  .intro h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .intro p {
    margin: 0 0 var(--tp-space-8);
    color: var(--tp-color-text-muted);
  }

  .cards {
    display: grid;
    gap: var(--tp-space-6);
  }

  .card {
    padding: var(--tp-space-6);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
    box-shadow: var(--tp-elevation-1);
  }

  .goal {
    display: flex;
    align-items: center;
    gap: var(--tp-space-6);
  }

  .card h2 {
    margin: 0 0 var(--tp-space-3);
    font-size: var(--tp-font-size-lg);
  }

  .card p {
    margin: 0;
    color: var(--tp-color-text-muted);
  }

  dl {
    display: grid;
    grid-template-columns: max-content 1fr;
    gap: var(--tp-space-2) var(--tp-space-6);
    margin: 0;
  }

  dt {
    color: var(--tp-color-text-muted);
  }

  dd {
    margin: 0;
    font-weight: var(--tp-font-weight-bold);
  }

  .error {
    color: var(--tp-color-danger);
  }
</style>
