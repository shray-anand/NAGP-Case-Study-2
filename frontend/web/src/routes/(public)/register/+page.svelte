<!--
  Registration (FR-008; specs/002 US3): email, display name, a new password and the team, each with
  its hint and 400 message. RegisterForm holds the fields, the team list and the request.
-->
<script lang="ts">
  import { onMount } from 'svelte';
  import { goto } from '$app/navigation';
  import { authMessages as m } from '#lib/messages/auth.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { RegisterForm } from '#lib/pages/register-form.svelte.ts';

  const form = new RegisterForm();
  onMount(() => void form.loadTeams());
  const loading = $derived(form.teams.state === 'loading');

  async function submit(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    if (await form.submit()) {
      await goto('/', { replace: true });
    }
  }
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.registerTitle)}</title>
</svelte:head>

<div class="tp-stack auth">
  <tp-page-header heading={m.registerTitle} lead={m.registerIntro}></tp-page-header>
  <form onsubmit={submit} novalidate>
    <tp-form-layout message={form.message} errors={form.errors}>
      <tp-form-field label={m.labels.email} controlId="email" error={form.errorOf('email')} required>
        <input id="email" type="email" autocomplete="email" bind:value={form.email} required />
      </tp-form-field>
      <tp-form-field
        label={m.labels.displayName}
        controlId="displayName"
        hint={m.displayNameHint}
        error={form.errorOf('displayName')}
        required
      >
        <input id="displayName" autocomplete="name" bind:value={form.displayName} required />
      </tp-form-field>
      <tp-form-field
        label={m.labels.password}
        controlId="password"
        hint={m.passwordHint}
        error={form.errorOf('password')}
        required
      >
        <input id="password" type="password" autocomplete="new-password" bind:value={form.password} required />
      </tp-form-field>
      <tp-form-field
        label={m.labels.teamId}
        controlId="teamId"
        hint={m.teamHint}
        error={form.errorOf('teamId')}
        required
      >
        <select id="teamId" name="teamId" bind:value={form.teamId} required disabled={loading}>
          <option value="">{loading ? m.loadingTeams : m.chooseTeam}</option>
          {#each form.teams.value ?? [] as team (team.id)}
            <option value={team.id}>{team.name}</option>
          {/each}
        </select>
      </tp-form-field>
      <tp-button slot="actions" variant="primary">
        <button type="submit" disabled={form.submitting}>{form.submitting ? m.registering : m.register}</button>
      </tp-button>
    </tp-form-layout>
  </form>
  <p>{m.alreadyRegistered} <a href="/signin">{m.signInLink}</a></p>
</div>

<style>
  .auth {
    max-inline-size: 32rem;
    margin-inline: auto;
  }

  p {
    margin: 0;
  }
</style>
