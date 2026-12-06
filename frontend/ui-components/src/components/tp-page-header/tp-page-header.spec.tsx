// tp-page-header behaviour (FR-002, contracts/ui-components.md): one h1, the lead and the actions.
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SAMPLE_TEXT as T } from '../../tests/constants';

describe('tp-page-header', () => {
  it('renders the heading as the h1 and the lead under it', async () => {
    const { root } = await render(<tp-page-header heading={T.habits} lead={T.habitsLead} />);
    expect(root.querySelectorAll('h1')).toHaveLength(1);
    expect(root.querySelector('h1')?.textContent).toBe(T.habits);
    expect(root.querySelector('.lead')?.textContent).toBe(T.habitsLead);
  });

  it('leaves the lead out when there is none', async () => {
    const { root } = await render(<tp-page-header heading={T.habits} />);
    expect(root.querySelector('.lead')).toBeNull();
  });

  it('places the actions slot in the header', async () => {
    const { root } = await render(
      <tp-page-header heading={T.habits}>
        <a slot="actions" href={T.newHabitPath}>
          {T.newHabit}
        </a>
      </tp-page-header>,
    );
    const link = root.querySelector('a')!;
    expect(link.closest('.actions')).not.toBeNull();
    expect(link.getAttribute('href')).toBe(T.newHabitPath);
  });

  it('renders the heading as text, never as HTML', async () => {
    const { root } = await render(<tp-page-header heading={T.markup} />);
    expect(root.querySelector('img')).toBeNull();
  });
});
