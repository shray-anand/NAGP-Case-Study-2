<script lang="ts">
  import { onMount } from 'svelte';
  import { goto } from '$app/navigation';
  import { ApiProblem, GENERIC_ERROR, identityApi } from '#lib/api/client.ts';
  import ErrorSummary from '#lib/components/ErrorSummary.svelte';
  import FormField from '#lib/components/FormField.svelte';
  import { session } from '#lib/session.svelte.ts';
  import { allTeams, type TeamRef } from '#lib/teams.ts';

  const labels = { email: 'Email address', displayName: 'Display name', password: 'Password', teamId: 'Team' };

  let email = $state('');
  let displayName = $state('');
  let password = $state('');
  let teamId = $state('');
  let teams = $state<TeamRef[] | null>(null);
  let fieldErrors = $state<Record<string, string[]>>({});
  let message = $state<string | null>(null);
  let submitting = $state(false);

  onMount(async () => {
    try {
      teams = await allTeams();
    } catch (error) {
      teams = [];
      message = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
    }
  });

  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (submitting) {
      return;
    }
    submitting = true;
    fieldErrors = {};
    message = null;
    try {
      session.signIn(await identityApi.register({ email, displayName, password, teamId }));
      session.setProfile(await identityApi.me());
      await goto('/', { replace: true });
    } catch (error) {
      if (error instanceof ApiProblem && error.status === 400) {
        fieldErrors = error.fieldErrors;
      } else {
        session.signOut();
        message = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      submitting = false;
    }
  }
</script>

<svelte:head>
  <title>Register · TeamPulse</title>
</svelte:head>

<section class="panel">
  <h1>Register</h1>
  <p class="intro">Join your team on TeamPulse. You start as an employee; an administrator can change your role later.</p>
  <ErrorSummary errors={fieldErrors} {labels} {message} />
  <form onsubmit={submit} novalidate>
    <FormField id="email" label={labels.email} type="email" autocomplete="email" bind:value={email} errors={fieldErrors.email} required />
    <FormField
      id="displayName"
      label={labels.displayName}
      autocomplete="name"
      hint="How your name appears to others. 1 to 100 characters."
      bind:value={displayName}
      errors={fieldErrors.displayName}
      required
    />
    <FormField
      id="password"
      label={labels.password}
      type="password"
      autocomplete="new-password"
      hint="12 to 128 characters. A few unrelated words make a strong password."
      bind:value={password}
      errors={fieldErrors.password}
      required
    />
    <FormField id="teamId" label={labels.teamId} hint="Your team. Ask an administrator if it isn't listed." errors={fieldErrors.teamId}>
      {#snippet control({ id, describedBy, invalid })}
        <select {id} name={id} bind:value={teamId} aria-describedby={describedBy} aria-invalid={invalid} required disabled={teams === null}>
          <option value="">{teams === null ? 'Loading teams…' : 'Choose a team'}</option>
          {#each teams ?? [] as team (team.id)}
            <option value={team.id}>{team.name}</option>
          {/each}
        </select>
      {/snippet}
    </FormField>
    <button type="submit" disabled={submitting}>{submitting ? 'Registering…' : 'Register'}</button>
  </form>
  <p class="alternative">Already registered? <a href="/signin">Sign in</a></p>
</section>

<style>
  .panel {
    max-inline-size: 32rem;
    margin: 0 auto;
    padding: var(--tp-space-8);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
    box-shadow: var(--tp-elevation-1);
  }

  h1 {
    margin: 0 0 var(--tp-space-2);
    font-size: var(--tp-font-size-xl);
  }

  .intro {
    margin: 0 0 var(--tp-space-6);
    color: var(--tp-color-text-muted);
  }

  button {
    inline-size: 100%;
    padding: var(--tp-space-3) var(--tp-space-4);
    border: none;
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-primary);
    color: var(--tp-color-on-primary);
    font: inherit;
    font-weight: var(--tp-font-weight-bold);
    cursor: pointer;
  }

  button:disabled {
    cursor: progress;
    opacity: 0.7;
  }

  .alternative {
    margin: var(--tp-space-6) 0 0;
    color: var(--tp-color-text-muted);
  }

  .alternative a {
    color: var(--tp-color-primary);
    font-weight: var(--tp-font-weight-bold);
  }
</style>
