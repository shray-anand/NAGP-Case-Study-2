// tp-status-badge behaviour (specs/003-habits-activity-logging contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';
import type { BadgeStatus } from './tp-status-badge';

async function badge(props: { status: string; label?: string }) {
  // Unknown statuses are passed on purpose, to check the fallback.
  const { root } = await render(<tp-status-badge status={props.status as BadgeStatus} label={props.label} />);
  return (root as HTMLElement).shadowRoot!.querySelector('.badge') as HTMLElement;
}

describe('tp-status-badge text', () => {
  it.each([
    ['done', 'Done'],
    ['missed', 'Missed'],
    ['unlogged', 'Not logged'],
    ['active', 'Active'],
    ['completed', 'Completed'],
    ['archived', 'Archived'],
  ])('shows %s as "%s"', async (status, text) => {
    const el = await badge({ status });
    expect(el.textContent).toBe(text);
    expect(el.getAttribute('data-status')).toBe(status);
    expect(el.classList.contains(status)).toBe(true);
  });

  it('uses label in place of the default text', async () => {
    const el = await badge({ status: 'done', label: 'Done today' });
    expect(el.textContent).toBe('Done today');
    expect(el.getAttribute('data-status')).toBe('done');
  });

  it('renders an unknown status as unlogged', async () => {
    const el = await badge({ status: 'exploded' });
    expect(el.textContent).toBe('Not logged');
    expect(el.getAttribute('data-status')).toBe('unlogged');
  });

  it('renders a prototype key as unlogged', async () => {
    const el = await badge({ status: 'toString' });
    expect(el.getAttribute('data-status')).toBe('unlogged');
  });
});

describe('tp-status-badge styling hooks', () => {
  it('exposes the badge part', async () => {
    const el = await badge({ status: 'missed' });
    expect(el.getAttribute('part')).toBe('badge');
  });
});
