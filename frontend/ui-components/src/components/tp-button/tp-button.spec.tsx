// tp-button behaviour (FR-014, contracts/ui-components.md): the slotted native control keeps its own
// semantics in every variant and size.
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';

describe('tp-button', () => {
  it.each(['primary', 'secondary', 'quiet', 'danger'])('reflects the %s variant for its styles', async (variant) => {
    const { root } = await render(
      <tp-button variant={variant as 'primary'}>
        <button type="button">{T.save}</button>
      </tp-button>,
    );
    expect(root.getAttribute('variant')).toBe(variant);
  });

  it('defaults to the secondary variant and the medium size', async () => {
    const { root } = await render(
      <tp-button>
        <button type="button">{T.save}</button>
      </tp-button>,
    );
    expect(root.getAttribute('variant')).toBe('secondary');
    expect(root.getAttribute('size')).toBe('md');
  });

  it('reflects the small size', async () => {
    const { root } = await render(
      <tp-button size="sm">
        <button type="button">{T.save}</button>
      </tp-button>,
    );
    expect(root.getAttribute('size')).toBe('sm');
  });

  it('keeps the slotted button in the light DOM, where its form and label still work', async () => {
    const { root } = await render(
      <form>
        <tp-button variant="primary">
          <button type="submit">{T.createHabit}</button>
        </tp-button>
      </form>,
    );
    const button = root.querySelector('button')!;
    expect(root.shadowRoot).toBeNull();
    expect(button.textContent).toBe(T.createHabit);
    expect(button.getAttribute('type')).toBe('submit');
    expect(button.closest('form')).not.toBeNull();
  });

  it('submits its form when the slotted submit button is clicked', async () => {
    const { root } = await render(
      <form>
        <tp-button variant="primary">
          <button type="submit">{T.createHabit}</button>
        </tp-button>
      </form>,
    );
    const form = root.tagName === 'FORM' ? (root as HTMLFormElement) : root.querySelector('form')!;
    let submitted = 0;
    form.addEventListener('submit', (event) => {
      event.preventDefault();
      submitted++;
    });
    form.querySelector('button')!.click();
    expect(submitted).toBe(1);
  });

  it('styles a slotted link the same way, keeping its href', async () => {
    const { root } = await render(
      <tp-button variant="primary">
        <a href={T.newHabitPath}>{T.newHabit}</a>
      </tp-button>,
    );
    expect(root.querySelector('a')?.getAttribute('href')).toBe(T.newHabitPath);
  });
});
