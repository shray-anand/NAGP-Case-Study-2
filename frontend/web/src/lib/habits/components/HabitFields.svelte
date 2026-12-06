<!--
  The fields the new-habit and edit forms share (specs/003 FR-036): name, description and who sees
  the habit, with the activity type field the form supplies between them. Each shows its 400 error.
-->
<script lang="ts">
  import { fieldError } from '#lib/core/forms.ts';
  import { habitMessages as m } from '#lib/messages/habits.ts';
  import type { HabitFieldsProps } from '../types.ts';

  let { fields, activityType }: HabitFieldsProps = $props();
</script>

<tp-form-field
  label={m.name}
  controlId="name"
  hint={m.nameHint}
  error={fieldError(fields.fieldErrors, 'name')}
  required
>
  <input id="name" bind:value={fields.name} required />
</tp-form-field>
<tp-form-field
  label={m.description}
  controlId="description"
  hint={m.descriptionHint}
  error={fieldError(fields.fieldErrors, 'description')}
>
  <textarea id="description" rows="3" bind:value={fields.description}></textarea>
</tp-form-field>
{@render activityType()}
<tp-form-field label={m.visibility} controlId="visibility" error={fieldError(fields.fieldErrors, 'visibility')}>
  <select id="visibility" bind:value={fields.visibility}>
    <option value="private">{m.onlyMe}</option>
    <option value="team-shared">{m.myTeam}</option>
  </select>
</tp-form-field>
