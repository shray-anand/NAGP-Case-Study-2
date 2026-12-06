// tp-section behaviour (FR-024, contracts/ui-components.md): the four states, the heading and the
// slots.
import { describe, expect, h, it, render, vi } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';
import { DEFAULT_LEVEL, NESTED_LEVEL } from './constants';
import type { SectionLevel, SectionState } from './types';

async function section(
  state: SectionState,
  props: { canRetry?: boolean; level?: SectionLevel; unavailableText?: string } = {},
) {
  return render(
    <tp-section
      heading={T.today}
      state={state}
      canRetry={props.canRetry ?? false}
      level={props.level ?? DEFAULT_LEVEL}
      unavailableText={props.unavailableText}
    >
      <a slot="actions" href={T.habitsPath}>
        {T.allHabits}
      </a>
      <p class="content">{T.twoHabits}</p>
      <p slot="empty" class="empty">
        {T.noHabits}
      </p>
    </tp-section>,
  );
}

const shown = (root: HTMLElement, selector: string): boolean => {
  const node = root.querySelector<HTMLElement>(selector);
  return node !== null && !node.hidden && node.closest('.body, .actions') !== null;
};

describe('tp-section', () => {
  it('names the section with its h2 heading and keeps the actions beside it', async () => {
    const { root } = await section('ready');
    const heading = root.querySelector('h2')!;
    expect(heading.textContent).toBe(T.today);
    expect(root.querySelector('section')?.getAttribute('aria-labelledby')).toBe(heading.id);
    expect(shown(root, 'a[slot="actions"]')).toBe(true);
  });

  it('renders an h3 inside another section', async () => {
    const { root } = await section('ready', { level: NESTED_LEVEL });
    expect(root.querySelector('h3')?.textContent).toBe(T.today);
    expect(root.querySelector('h2')).toBeNull();
  });

  it('gives each section its own heading id', async () => {
    const first = await section('ready');
    const second = await section('ready');
    expect(first.root.querySelector('h2')?.id).not.toBe(second.root.querySelector('h2')?.id);
  });

  it('shows the content only when ready', async () => {
    const { root } = await section('ready');
    expect(shown(root, '.content')).toBe(true);
    expect(shown(root, '.empty')).toBe(false);
    expect(root.querySelector('section')?.getAttribute('aria-busy')).toBe('false');
  });

  it('shows the empty slot only when empty', async () => {
    const { root } = await section('empty');
    expect(shown(root, '.empty')).toBe(true);
    expect(shown(root, '.content')).toBe(false);
  });

  it('is busy and shows the loading text while loading', async () => {
    const { root } = await section('loading');
    expect(root.querySelector('section')?.getAttribute('aria-busy')).toBe('true');
    expect(root.querySelector('.note')?.textContent).toBe('Loading…');
    expect(shown(root, '.content')).toBe(false);
    expect(shown(root, '.empty')).toBe(false);
  });

  it('puts the unavailable text in a status region, without retry unless asked', async () => {
    const { root } = await section('unavailable', { unavailableText: T.genericError });
    const status = root.querySelector('[role="status"]')!;
    expect(status.textContent).toBe(T.genericError);
    expect(status.querySelector('button')).toBeNull();
    expect(shown(root, '.content')).toBe(false);
  });

  it('emits tpRetry from the retry button', async () => {
    const { root } = await section('unavailable', { canRetry: true });
    const retry = vi.fn();
    root.addEventListener('tpRetry', retry);
    const button = root.querySelector<HTMLButtonElement>('[role="status"] button')!;
    expect(button.textContent).toBe('Retry');
    button.click();
    expect(retry).toHaveBeenCalledTimes(1);
  });
});
