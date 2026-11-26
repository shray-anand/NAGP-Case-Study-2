// tp-progress-ring behaviour and accessibility (contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';

async function ring(props: { value?: number; label?: string; size?: 'sm' | 'md' | 'lg' }) {
  const { root } = await render(<tp-progress-ring label="Weekly goal" {...props} />);
  return root as HTMLElement;
}

const shadow = (el: HTMLElement) => el.shadowRoot!;

describe('tp-progress-ring value', () => {
  it.each([
    [35, '35'],
    [0, '0'],
    [100, '100'],
    [150, '100'],
    [-20, '0'],
    [42.6, '43'],
  ])('value %s gives aria-valuenow %s', async (value, expected) => {
    const el = await ring({ value });
    expect(el.getAttribute('aria-valuenow')).toBe(expected);
    expect(shadow(el).querySelector('.value')?.textContent).toBe(`${expected}%`);
  });

  it('treats NaN as 0', async () => {
    const el = await ring({ value: Number.NaN });
    expect(el.getAttribute('aria-valuenow')).toBe('0');
  });

  it('defaults to 0', async () => {
    const el = await ring({});
    expect(el.getAttribute('aria-valuenow')).toBe('0');
  });
});

describe('tp-progress-ring accessibility', () => {
  it('exposes progressbar semantics on the host', async () => {
    const el = await ring({ value: 35 });
    expect(el.getAttribute('role')).toBe('progressbar');
    expect(el.getAttribute('aria-valuemin')).toBe('0');
    expect(el.getAttribute('aria-valuemax')).toBe('100');
    expect(el.getAttribute('aria-label')).toBe('Weekly goal');
  });

  it('hides the decorative SVG from assistive technology', async () => {
    const el = await ring({ value: 35 });
    expect(shadow(el).querySelector('svg')?.getAttribute('aria-hidden')).toBe('true');
  });
});

describe('tp-progress-ring sizes', () => {
  it.each(['sm', 'md', 'lg'] as const)('renders size %s', async (size) => {
    const el = await ring({ value: 50, size });
    expect(el.getAttribute('size')).toBe(size);
    expect(shadow(el).querySelector('svg')).not.toBeNull();
    expect(shadow(el).querySelector('.value')?.textContent).toBe('50%');
  });

  it('defaults to md', async () => {
    const el = await ring({ value: 50 });
    expect(el.getAttribute('size')).toBe('md');
  });
});
