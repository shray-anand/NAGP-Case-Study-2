<!--
  The summary at the top of a form (FR-036): a form-level message, and each field error linked to
  its field. Announced to screen readers when it appears.
-->
<script lang="ts">
  interface Props {
    errors?: Record<string, readonly string[]>;
    labels?: Record<string, string>;
    message?: string | null;
  }

  let { errors = {}, labels = {}, message = null }: Props = $props();

  const entries = $derived(Object.entries(errors).filter(([, messages]) => messages.length > 0));
</script>

{#if message || entries.length > 0}
  <div class="summary" role="alert">
    {#if message}
      <p class="message">{message}</p>
    {/if}
    {#if entries.length > 0}
      <p class="title">Check the following:</p>
      <ul>
        {#each entries as [field, messages] (field)}
          <li><a href="#{field}">{labels[field] ?? field}: {messages.join(' ')}</a></li>
        {/each}
      </ul>
    {/if}
  </div>
{/if}

<style>
  .summary {
    margin-block-end: var(--tp-space-6);
    padding: var(--tp-space-4);
    border: 1px solid var(--tp-color-danger);
    border-inline-start-width: var(--tp-space-1);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
  }

  .message,
  .title {
    margin: 0;
    font-weight: var(--tp-font-weight-bold);
  }

  ul {
    margin: var(--tp-space-2) 0 0;
    padding-inline-start: var(--tp-space-5);
  }

  a {
    color: var(--tp-color-danger);
  }
</style>
