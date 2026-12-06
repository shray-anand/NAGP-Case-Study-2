// tp-form-layout behaviour (FR-014, contracts/ui-components.md): fields, actions last, and a summary
// of the form's message and field errors.
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';

describe('tp-form-layout', () => {
  it('puts the fields first and the actions slot last', async () => {
    const { root } = await render(
      <tp-form-layout>
        <button slot="actions" type="submit">
          {T.save}
        </button>
        <input id="name" />
      </tp-form-layout>,
    );
    const fields = root.querySelector('.fields')!;
    const actions = root.querySelector('.actions')!;
    expect(fields.querySelector('input')).not.toBeNull();
    expect(actions.querySelector('button')).not.toBeNull();
    expect(fields.compareDocumentPosition(actions) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('reflects one or two columns', async () => {
    const one = await render(<tp-form-layout />);
    expect(one.root.getAttribute('columns')).toBe('1');
    const two = await render(<tp-form-layout columns={2} />);
    expect(two.root.getAttribute('columns')).toBe('2');
  });

  it('shows no summary while there is nothing to report', async () => {
    const { root } = await render(<tp-form-layout />);
    expect(root.querySelector('[role="alert"]')).toBeNull();
  });

  it('announces the form message and links each field error to its field', async () => {
    const { root } = await render(
      <tp-form-layout
        message={T.signInFailed}
        errors={[
          { field: 'email', label: T.email, messages: [T.emailError] },
          { field: 'password', label: T.password, messages: [] },
        ]}
      />,
    );
    const summary = root.querySelector('[role="alert"]')!;
    expect(summary.querySelector('.message')?.textContent).toBe(T.signInFailed);
    expect(summary.querySelector('.title')?.textContent).toBe('Check the following:');
    const links = [...summary.querySelectorAll('a')];
    expect(links.map((a) => [a.getAttribute('href'), a.textContent])).toEqual([
      ['#email', `${T.email}: ${T.emailError}`],
    ]);
  });
});
