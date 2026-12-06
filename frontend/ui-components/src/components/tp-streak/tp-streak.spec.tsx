// tp-streak behaviour (specs/004-event-pipeline-streaks contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';
import type { StreakState } from './types';

async function streak(props: { current?: number; longest?: number; state?: string }) {
  // Unknown states are passed on purpose, to check the fallback.
  const { root } = await render(
    <tp-streak current={props.current} longest={props.longest} state={props.state as StreakState} />,
  );
  return (root as HTMLElement).shadowRoot!.querySelector('.streak') as HTMLElement;
}

/** The visible words, without the decorative separator. */
const words = (el: HTMLElement) => [...el.querySelectorAll('.text, .best')].map((part) => part.textContent ?? '');

describe('tp-streak rendering', () => {
  it('shows "No streak yet" when the longest streak is 0', async () => {
    const el = await streak({ current: 0, longest: 0 });
    expect(words(el)).toEqual(['No streak yet']);
    expect(el.getAttribute('data-state')).toBe('none');
    expect(el.querySelector('[part="best"]')).toBeNull();
  });

  it('defaults to "No streak yet"', async () => {
    const el = await streak({});
    expect(words(el)).toEqual(['No streak yet']);
  });

  it('shows the current and the best streak', async () => {
    const el = await streak({ current: 3, longest: 5 });
    expect(words(el)).toEqual(['3-day streak', 'Best: 5 days']);
    expect(el.getAttribute('data-state')).toBe('active');
  });

  it('uses the singular for one day', async () => {
    const el = await streak({ current: 1, longest: 1 });
    expect(words(el)).toEqual(['1-day streak', 'Best: 1 day']);
  });

  it('shows "No current streak" with the best when the current streak is 0', async () => {
    const el = await streak({ current: 0, longest: 4 });
    expect(words(el)).toEqual(['No current streak', 'Best: 4 days']);
    expect(el.getAttribute('data-state')).toBe('lapsed');
  });

  it('never shows a best below the current streak', async () => {
    const el = await streak({ current: 6, longest: 2 });
    expect(words(el)).toEqual(['6-day streak', 'Best: 6 days']);
  });

  it.each([
    { current: -3, longest: -1 },
    { current: 2.5, longest: 0.5 },
    { current: Number.NaN, longest: Number.NaN },
  ])('renders current $current and longest $longest as 0', async ({ current, longest }) => {
    const el = await streak({ current, longest });
    expect(words(el)).toEqual(['No streak yet']);
  });

  it('treats a negative current streak as 0 and keeps a valid best', async () => {
    const el = await streak({ current: -2, longest: 3 });
    expect(words(el)).toEqual(['No current streak', 'Best: 3 days']);
  });

  it('shows "Checking streak…" while loading', async () => {
    const el = await streak({ current: 3, longest: 5, state: 'loading' });
    expect(words(el)).toEqual(['Checking streak…']);
    expect(el.getAttribute('data-state')).toBe('loading');
    expect(el.querySelector('.dot')?.getAttribute('aria-hidden')).toBe('true');
  });

  it('shows "Streak temporarily unavailable" when streaks cannot be read', async () => {
    const el = await streak({ current: 3, longest: 5, state: 'unavailable' });
    expect(words(el)).toEqual(['Streak temporarily unavailable']);
    expect(el.getAttribute('data-state')).toBe('unavailable');
  });

  it('renders an unknown state as ready', async () => {
    const el = await streak({ current: 2, longest: 2, state: 'exploded' });
    expect(words(el)).toEqual(['2-day streak', 'Best: 2 days']);
  });
});

describe('tp-streak accessibility', () => {
  it.each(['ready', 'loading', 'unavailable'])('puts the %s text in a polite status region', async (state) => {
    const el = await streak({ current: 2, longest: 3, state });
    expect(el.tagName.toLowerCase()).toBe('span');
    expect(el.getAttribute('role')).toBe('status');
    expect(el.getAttribute('aria-live')).toBe('polite');
  });

  it('hides the separator from assistive technology', async () => {
    const el = await streak({ current: 2, longest: 3 });
    expect(el.querySelector('.separator')?.getAttribute('aria-hidden')).toBe('true');
  });
});

describe('tp-streak styling hooks', () => {
  it('exposes the streak and best parts', async () => {
    const el = await streak({ current: 2, longest: 3 });
    expect(el.getAttribute('part')).toBe('streak');
    expect(el.querySelector('[part="best"]')?.textContent).toBe('Best: 3 days');
  });
});
