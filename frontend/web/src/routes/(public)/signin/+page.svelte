<!--
  Sign-in (FR-008, FR-018; specs/002 US1): native email and password inputs with autofill, sent with
  Enter or the button. SignInForm holds the fields and the request.
-->
<script lang="ts">
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { authMessages as m } from '#lib/messages/auth.ts';
  import { commonMessages } from '#lib/messages/common.ts';
  import { SignInForm } from '#lib/pages/sign-in-form.svelte.ts';

  const form = new SignInForm();

  async function submit(event: SubmitEvent): Promise<void> {
    event.preventDefault();
    const target = await form.submit(page.url.searchParams.get('returnTo'));
    if (target) {
      await goto(target, { replace: true });
    }
  }
</script>

<svelte:head>
  <title>{commonMessages.pageTitle(m.signInTitle)}</title>
</svelte:head>

<div class="tp-stack auth">
  <tp-page-header heading={m.signInTitle} lead={m.signInIntro}></tp-page-header>
  <form onsubmit={submit} novalidate>
    <tp-form-layout message={form.message} errors={form.errors}>
      <tp-form-field label={m.labels.email} controlId="email" error={form.errorOf('email')} required>
        <input id="email" type="email" autocomplete="username" bind:value={form.email} required />
      </tp-form-field>
      <tp-form-field label={m.labels.password} controlId="password" error={form.errorOf('password')} required>
        <input id="password" type="password" autocomplete="current-password" bind:value={form.password} required />
      </tp-form-field>
      <tp-button slot="actions" variant="primary">
        <button type="submit" disabled={form.submitting}>{form.submitting ? m.signingIn : m.signIn}</button>
      </tp-button>
    </tp-form-layout>
  </form>
  <p>{m.newHere} <a href="/register">{m.registerLink}</a></p>
</div>

<style>
  .auth {
    max-inline-size: 28rem;
    margin-inline: auto;
  }

  p {
    margin: 0;
  }
</style>
