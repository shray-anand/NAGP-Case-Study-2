<!--
  A labelled form control with its hint and field errors (FR-036). The id is the API field name,
  so the error summary can link to it. Pass `control` to render a custom control, such as a select,
  with the same label, hint and error wiring.
-->
<script lang="ts">
  import type { Snippet } from 'svelte';

  interface ControlProps {
    id: string;
    describedBy: string | undefined;
    invalid: boolean;
  }

  interface Props {
    id: string;
    label: string;
    value?: string;
    type?: 'text' | 'email' | 'password';
    autocomplete?: AutoFill;
    hint?: string;
    errors?: readonly string[];
    required?: boolean;
    control?: Snippet<[ControlProps]>;
  }

  let {
    id,
    label,
    value = $bindable(''),
    type = 'text',
    autocomplete,
    hint,
    errors = [],
    required = false,
    control,
  }: Props = $props();

  const invalid = $derived(errors.length > 0);
  const describedBy = $derived(
    [hint ? `${id}-hint` : null, invalid ? `${id}-error` : null].filter((part) => part !== null).join(' ') || undefined,
  );
</script>

<div class="field" class:invalid>
  <label for={id}>{label}</label>
  {#if hint}
    <p class="hint" id="{id}-hint">{hint}</p>
  {/if}
  {#if control}
    {@render control({ id, describedBy, invalid })}
  {:else}
    <input
      {id}
      name={id}
      {type}
      {autocomplete}
      {required}
      bind:value
      aria-invalid={invalid}
      aria-describedby={describedBy}
    />
  {/if}
  {#if invalid}
    <p class="error" id="{id}-error">{errors.join(' ')}</p>
  {/if}
</div>

<style>
  .field {
    display: grid;
    gap: var(--tp-space-1);
    margin-block-end: var(--tp-space-4);
  }

  label {
    font-weight: var(--tp-font-weight-bold);
  }

  .hint {
    margin: 0;
    color: var(--tp-color-text-muted);
    font-size: var(--tp-font-size-sm);
  }

  .error {
    margin: 0;
    color: var(--tp-color-danger);
    font-size: var(--tp-font-size-sm);
    font-weight: var(--tp-font-weight-bold);
  }

  .field :global(input),
  .field :global(select) {
    padding: var(--tp-space-2) var(--tp-space-3);
    border: 1px solid var(--tp-color-border);
    border-radius: var(--tp-radius-sm);
    background: var(--tp-color-surface-raised);
    color: var(--tp-color-text);
    font: inherit;
  }

  .invalid :global(input),
  .invalid :global(select) {
    border-color: var(--tp-color-danger);
  }
</style>
