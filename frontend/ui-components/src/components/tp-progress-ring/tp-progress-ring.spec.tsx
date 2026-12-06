// tp-progress-ring behaviour and accessibility (contracts/ui-components.md).
import { describe, expect, h, it, render } from '@stencil/vitest';
import { SPEC_TEXT } from '../../tests/constants';

async function ring(props: { value?: number; label?: string; size?: 'sm' | 'md' | 'lg' }) {
  const { root } = await render(<tp-progress-ring label={SPEC_TEXT.goal} {...props} />);
  return root as HTMLElement;
}

const shadow = (el: HTMLElement) => el.shadowRoot!;

describe('tp-progress-ring value', () => {
  it.each([
    { value: 35, expected: '35' },
    { value: 0, expected: '0' },
    { value: 100, expected: '100' },
    { value: 150, expected: '100' },
    { value: -20, expected: '0' },
    { value: 42.6, expected: '43' },
  ])('value $value gives aria-valuenow $expected', async ({ value, expected }) => {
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
