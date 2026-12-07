// tp-empty-state behaviour (FR-007, contracts/ui-components.md): the message and the action slot.
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';

describe('tp-empty-state', () => {
  it('shows the message and the slotted next step', async () => {
    const { root } = await render(
      <tp-empty-state message={T.noHabits}>
        <a slot="action" href={T.newHabitPath}>
          {T.createHabit}
        </a>
      </tp-empty-state>,
    );
    expect(root.querySelector('.message')?.textContent).toBe(T.noHabits);
    const link = root.querySelector('a')!;
    expect(link.closest('.action')).not.toBeNull();
    expect(link.textContent?.trim()).toBe(T.createHabit);
  });

  it('renders the message as text, never as HTML', async () => {
    const { root } = await render(<tp-empty-state message={T.markup} />);
    expect(root.querySelector('img')).toBeNull();
  });
});

describe('tp-empty-state in a section that is not empty', () => {
  it('stays out of sight when the section parks it with hidden', async () => {
    const { root } = await render(
      <tp-section heading={T.today} state="ready">
        <p>{T.twoHabits}</p>
        <tp-empty-state slot="empty" message={T.noHabits} />
      </tp-section>,
    );
    const empty = root.querySelector<HTMLElement>('tp-empty-state')!;
    expect(empty.hidden).toBe(true);
    expect(getComputedStyle(empty).display).toBe('none');
  });
});
