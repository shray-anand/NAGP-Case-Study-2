// tp-progress-card behaviour (specs/005-challenges-leaderboards-badges contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';
import type { ProgressCardSpecProps } from '../../tests/types';
import type { ProgressCardState } from './types';

async function card(props: ProgressCardSpecProps): Promise<ShadowRoot> {
  // Unknown states are passed on purpose, to check the fallback.
  const { root } = await render(
    <tp-progress-card
      heading={props.heading ?? 'January Move'}
      value={props.value}
      valueText={props.valueText}
      detail={props.detail}
      state={props.state as ProgressCardState}
      href={props.href}
    />,
  );
  return (root as HTMLElement).shadowRoot!;
}

const ring = (shadow: ShadowRoot) =>
  shadow.querySelector('tp-progress-ring') as HTMLElement & { value: number; label: string };

describe('tp-progress-card', () => {
  it('shows the heading, the ring, the value line and the detail', async () => {
    const value = 26;
    const shadow = await card({ value, valueText: '4 of 15 days', detail: 'Rank 2 of 5' });
    expect(shadow.querySelector('[part="heading"]')?.textContent).toBe('January Move');
    expect(shadow.querySelector('[part="value"]')?.textContent).toBe('4 of 15 days');
    expect(shadow.querySelector('[part="detail"]')?.textContent).toBe('Rank 2 of 5');
    expect(ring(shadow).value).toBe(value);
  });

  it('labels the ring with the heading and the value text', async () => {
    const shadow = await card({ value: 26, valueText: '4 of 15 days' });
    expect(ring(shadow).label).toBe('January Move: 4 of 15 days');
  });

  it.each([
    { value: -5, shown: 0 },
    { value: 140, shown: 100 },
    { value: Number.NaN, shown: 0 },
  ])('clamps $value to $shown', async ({ value, shown }) => {
    const shadow = await card({ value, valueText: 'x' });
    expect(ring(shadow).value).toBe(shown);
  });

  it('puts the value line in a polite status region', async () => {
    const shadow = await card({ valueText: '1 of 2 days' });
    const value = shadow.querySelector('[part="value"]')!;
    expect(value.getAttribute('role')).toBe('status');
    expect(value.getAttribute('aria-live')).toBe('polite');
  });

  it('links the heading when href is set, and renders it as text', async () => {
    const shadow = await card({ heading: '<b>Move</b>', href: '/challenges/1' });
    const link = shadow.querySelector('[part="heading"] a');
    expect(link?.getAttribute('href')).toBe('/challenges/1');
    expect(link?.textContent).toBe('<b>Move</b>');
    expect(shadow.querySelector('[part="heading"] b')).toBeNull();
  });

  it('has no link without href', async () => {
    const shadow = await card({});
    expect(shadow.querySelector('[part="heading"] a')).toBeNull();
  });

  it('shows "Loading…" and an empty ring while loading', async () => {
    const shadow = await card({ value: 80, valueText: '4 of 5 days', detail: 'Rank 1', state: 'loading' });
    expect(shadow.querySelector('[part="value"]')?.textContent).toBe('Loading…');
    expect(ring(shadow).value).toBe(0);
    expect(shadow.querySelector('[part="detail"]')).toBeNull();
  });

  it('shows "Temporarily unavailable" when it cannot be read', async () => {
    const shadow = await card({ value: 80, valueText: '4 of 5 days', state: 'unavailable' });
    expect(shadow.querySelector('[part="value"]')?.textContent).toBe('Temporarily unavailable');
    expect(ring(shadow).value).toBe(0);
  });

  it('renders an unknown state as ready', async () => {
    const shadow = await card({ value: 50, valueText: '1 of 2 days', state: 'exploded' });
    expect(shadow.querySelector('[part="value"]')?.textContent).toBe('1 of 2 days');
  });

  it('leaves out an empty detail line', async () => {
    const shadow = await card({ valueText: '1 of 2 days' });
    expect(shadow.querySelector('[part="detail"]')).toBeNull();
  });

  it('is an article with the card part', async () => {
    const shadow = await card({});
    expect(shadow.querySelector('article')?.getAttribute('part')).toBe('card');
  });
});
