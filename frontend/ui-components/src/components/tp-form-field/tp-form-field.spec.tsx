// tp-form-field behaviour (FR-014, FR-018, contracts/ui-components.md): the label names the slotted
// control, and the hint and error describe it.
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';

async function field(props: {
  hint?: string | null;
  error?: string | null;
  required?: boolean;
  requiredText?: string;
}) {
  const { root, waitForChanges, setProps } = await render(
    <tp-form-field
      label={T.email}
      controlId="email"
      hint={props.hint ?? null}
      error={props.error ?? null}
      required={props.required ?? false}
      requiredText={props.requiredText}
    >
      <input id="email" name="email" type="email" autocomplete="username" />
    </tp-form-field>,
  );
  await waitForChanges();
  return { root, input: root.querySelector('input')!, waitForChanges, setProps };
}

describe('tp-form-field', () => {
  it('labels the slotted control through for, in the light DOM', async () => {
    const { root, input } = await field({});
    const label = root.querySelector('label')!;
    expect(label.getAttribute('for')).toBe('email');
    expect(label.textContent).toBe(T.email);
    expect(input.closest('tp-form-field')).toBe(root);
    expect(input.getAttribute('autocomplete')).toBe('username');
  });

  it('links the hint and marks the control valid', async () => {
    const { root, input } = await field({ hint: T.emailHint });
    expect(root.querySelector('#email-hint')?.textContent).toBe(T.emailHint);
    expect(input.getAttribute('aria-describedby')).toBe('email-hint');
    expect(input.getAttribute('aria-invalid')).toBe('false');
  });

  it('links the error after the hint and marks the control invalid', async () => {
    const { root, input } = await field({ hint: T.emailHint, error: T.emailError });
    expect(root.querySelector('#email-error')?.textContent).toBe(T.emailError);
    expect(input.getAttribute('aria-describedby')).toBe('email-hint email-error');
    expect(input.getAttribute('aria-invalid')).toBe('true');
  });

  it('removes the links when the hint and error go away', async () => {
    const { root, input, setProps, waitForChanges } = await field({ error: T.emailError });
    await setProps({ error: null });
    await waitForChanges();
    expect(root.querySelector('#email-error')).toBeNull();
    expect(input.hasAttribute('aria-describedby')).toBe(false);
    expect(input.getAttribute('aria-invalid')).toBe('false');
  });

  it('shows the required text, with an English default the app can replace', async () => {
    const { root } = await field({ required: true });
    expect(root.querySelector('.required')?.textContent).toBe('required');
    const replaced = await field({ required: true, requiredText: T.needed });
    expect(replaced.root.querySelector('.required')?.textContent).toBe(T.needed);
  });

  it('renders the label and error as text, never as HTML', async () => {
    const { root } = await field({ error: T.markup });
    expect(root.querySelector('img')).toBeNull();
  });
});
