// tp-confirm-dialog behaviour (FR-014, FR-017, contracts/ui-components.md): opens as a modal, confirms
// and cancels, and returns focus to the opener. jsdom has no showModal, so the spec stubs it.
import { afterEach, beforeEach, describe, expect, h, it, render, vi } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';

const showModal = vi.fn(function (this: HTMLDialogElement) {
  this.setAttribute('open', '');
});
const close = vi.fn(function (this: HTMLDialogElement) {
  this.removeAttribute('open');
});

async function dialog(props: { tone?: 'default' | 'danger'; confirmLabel?: string } = {}) {
  const opener = document.createElement('button');
  document.body.append(opener);
  opener.focus();
  const rendered = await render(
    <tp-confirm-dialog
      heading={T.deleteQuestion}
      message={T.deleteConsequence}
      tone={props.tone ?? 'default'}
      confirmLabel={props.confirmLabel}
    />,
  );
  const events = { confirm: vi.fn(), cancel: vi.fn() };
  rendered.root.addEventListener('tpConfirm', events.confirm);
  rendered.root.addEventListener('tpCancel', events.cancel);
  await rendered.setProps({ open: true });
  await rendered.waitForChanges();
  const native = rendered.root.querySelector('dialog')!;
  const [cancel, confirm] = [...native.querySelectorAll('button')];
  return { ...rendered, opener, native, cancel, confirm, events };
}

describe('tp-confirm-dialog', () => {
  beforeEach(() => {
    HTMLDialogElement.prototype.showModal = showModal;
    HTMLDialogElement.prototype.close = close;
  });

  afterEach(() => {
    vi.clearAllMocks();
    document.body.innerHTML = '';
  });

  it('opens as a modal on open, named by its heading, with focus on Cancel', async () => {
    const { native, cancel } = await dialog();
    expect(showModal).toHaveBeenCalledTimes(1);
    expect(native.hasAttribute('open')).toBe(true);
    expect(native.querySelector(`#${native.getAttribute('aria-labelledby')}`)?.textContent).toBe(T.deleteQuestion);
    expect(native.querySelector('.message')?.textContent).toBe(T.deleteConsequence);
    expect(document.activeElement).toBe(cancel);
  });

  it('emits tpConfirm, closes and returns focus to the opener', async () => {
    const { root, native, confirm, events, opener, waitForChanges } = await dialog();
    confirm.click();
    await waitForChanges();
    expect(events.confirm).toHaveBeenCalledTimes(1);
    expect(events.cancel).not.toHaveBeenCalled();
    expect(native.hasAttribute('open')).toBe(false);
    expect(root.hasAttribute('open')).toBe(false);
    expect(document.activeElement).toBe(opener);
  });

  it('emits tpCancel from the cancel button', async () => {
    const { cancel, events, waitForChanges } = await dialog();
    cancel.click();
    await waitForChanges();
    expect(events.cancel).toHaveBeenCalledTimes(1);
    expect(events.confirm).not.toHaveBeenCalled();
  });

  it('emits tpCancel on Escape', async () => {
    const { native, events, waitForChanges } = await dialog();
    native.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    await waitForChanges();
    expect(events.cancel).toHaveBeenCalledTimes(1);
    expect(native.hasAttribute('open')).toBe(false);
  });

  it('emits tpCancel on a backdrop click, but not on a click inside the panel', async () => {
    const { native, events, waitForChanges } = await dialog();
    native.querySelector<HTMLElement>('.message')!.click();
    expect(events.cancel).not.toHaveBeenCalled();
    native.click();
    await waitForChanges();
    expect(events.cancel).toHaveBeenCalledTimes(1);
  });

  it('styles the confirm button as destructive for tone="danger" and uses the given label', async () => {
    const { root, confirm } = await dialog({ tone: 'danger', confirmLabel: T.deleteChallenge });
    expect(root.getAttribute('tone')).toBe('danger');
    expect(confirm.closest('tp-button')?.getAttribute('variant')).toBe('danger');
    expect(confirm.textContent).toBe(T.deleteChallenge);
  });

  it('defaults the labels to Confirm and Cancel, with a primary confirm', async () => {
    const { cancel, confirm } = await dialog();
    expect(cancel.textContent).toBe('Cancel');
    expect(confirm.textContent).toBe('Confirm');
    expect(confirm.closest('tp-button')?.getAttribute('variant')).toBe('primary');
  });
});
