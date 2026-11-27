<script lang="ts">
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { ApiProblem, GENERIC_ERROR, identityApi } from '#lib/api/client.ts';
  import ErrorSummary from '#lib/components/ErrorSummary.svelte';
  import FormField from '#lib/components/FormField.svelte';
  import { safeReturnTo } from '#lib/return-to.ts';
  import { session } from '#lib/session.svelte.ts';

  /** The one message for every failed sign-in (FR-012). The problem body is never shown. */
  const SIGN_IN_FAILED =
    'The email address or password is incorrect, or sign-in is temporarily blocked. Try again later.';

  const labels = { email: 'Email address', password: 'Password' };

  let email = $state('');
  let password = $state('');
  let fieldErrors = $state<Record<string, string[]>>({});
  let message = $state<string | null>(null);
  let submitting = $state(false);

  async function submit(event: SubmitEvent) {
    event.preventDefault();
    if (submitting) {
      return;
    }
    submitting = true;
    fieldErrors = {};
    message = null;
    try {
      session.signIn(await identityApi.signIn({ email, password }));
      session.setProfile(await identityApi.me());
      await goto(safeReturnTo(page.url.searchParams.get('returnTo')), { replace: true });
    } catch (error) {
      session.signOut();
      if (error instanceof ApiProblem && error.status === 400) {
        fieldErrors = error.fieldErrors;
      } else if (error instanceof ApiProblem && error.status === 401) {
        message = SIGN_IN_FAILED;
      } else {
        message = error instanceof ApiProblem ? error.displayMessage : GENERIC_ERROR;
      }
    } finally {
      submitting = false;
    }
  }
</script>

<svelte:head>
  <title>Sign in · TeamPulse</title>
</svelte:head>

<section class="panel">
  <h1>Sign in</h1>
  <ErrorSummary errors={fieldErrors} {labels} {message} />
  <form onsubmit={submit} novalidate>
    <FormField id="email" label={labels.email} type="email" autocomplete="username" bind:value={email} errors={fieldErrors.email} required />
    <FormField
      id="password"
      label={labels.password}
      type="password"
      autocomplete="current-password"
      bind:value={password}
      errors={fieldErrors.password}
      required
    />
    <button type="submit" disabled={submitting}>{submitting ? 'Signing in…' : 'Sign in'}</button>
  </form>
  <p class="alternative">New to TeamPulse? <a href="/register">Register</a></p>
</section>

<style>
  .panel {
    max-inline-size: 28rem;
    margin: 0 auto;
    padding: var(--tp-space-8);
    background: var(--tp-color-surface-raised);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-md);
    box-shadow: var(--tp-elevation-1);
  }

  h1 {
    margin: 0 0 var(--tp-space-6);
    font-size: var(--tp-font-size-xl);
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
