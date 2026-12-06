// The design tokens meet WCAG 2.2 AA and keep the trend colours apart for every reader (FR-016,
// specs/009-ui-makeover-standards contracts/design-tokens.md, research R9).
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { contrast, leastSeparation, luminance } from '../tests/colour';
import {
  DEUTERANOPIA,
  GREY_ON_WHITE_CONTRAST,
  MAX_CONTRAST,
  NON_COLOUR_TOKENS,
  PAIRS,
  PROTANOPIA,
  RATIO_PRECISION,
  ROLES,
  SPACE_STEPS,
  SPACE_UNIT_PX,
  TREND_SEPARATION_DEFICIENT,
  TREND_SEPARATION_FULL,
  TREND_SERIES,
} from '../tests/constants';

const css = readFileSync(new URL('./tokens.css', import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');
// The root block only: the reduced-motion block overrides durations and isn't a second definition.
const root = css.slice(css.indexOf(':root'), css.indexOf('}', css.indexOf(':root')));

const tokens = new Map<string, string>();
for (const match of root.matchAll(/(--tp-[a-z0-9-]+)\s*:\s*([^;]+);/g)) {
  tokens.set(match[1]!, match[2]!.trim());
}

/** A token's value, failing the test when it isn't defined. */
function token(name: string): string {
  const value = tokens.get(name);
  expect(value, `${name} is defined`).toBeDefined();
  return value!;
}

describe('design token contrast', () => {
  it.each(PAIRS)('%s on %s reaches %d:1', (foreground, background, minimum) => {
    expect(contrast(token(foreground), token(background))).toBeGreaterThanOrEqual(minimum);
  });

  it('gives every colour token exactly one role', () => {
    const colourTokens = [...tokens.keys()].filter((name) => name.startsWith('--tp-color-'));
    expect(colourTokens.filter((name) => !(name in ROLES))).toEqual([]);
    expect(Object.keys(ROLES).filter((name) => !tokens.has(name))).toEqual([]);
  });

  it('keeps the trend gridlines lighter than every series colour, so the data stays in front', () => {
    const grid = luminance(token('--tp-color-trend-grid'));
    for (const name of [...TREND_SERIES, '--tp-color-trend-withheld']) {
      expect(grid, `--tp-color-trend-grid is lighter than ${name}`).toBeGreaterThan(luminance(token(name)));
    }
  });

  it('keeps every pair of trend colours apart with full colour vision and under protanopia and deuteranopia', () => {
    const series = TREND_SERIES.map(token);
    expect(leastSeparation(series)).toBeGreaterThanOrEqual(TREND_SEPARATION_FULL);
    expect(leastSeparation(series, PROTANOPIA)).toBeGreaterThanOrEqual(TREND_SEPARATION_DEFICIENT);
    expect(leastSeparation(series, DEUTERANOPIA)).toBeGreaterThanOrEqual(TREND_SEPARATION_DEFICIENT);
  });

  it('computes known WCAG ratios', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(MAX_CONTRAST, RATIO_PRECISION);
    expect(contrast('#777777', '#ffffff')).toBeCloseTo(GREY_ON_WHITE_CONTRAST, RATIO_PRECISION);
  });

  it('rejects the darkened teal R9 first proposed, which deuteranopia would merge with another series', () => {
    const series = TREND_SERIES.map(token).map((value, i) => (i === 2 ? '#218a88' : value));
    expect(leastSeparation(series, DEUTERANOPIA)).toBeLessThan(TREND_SEPARATION_DEFICIENT);
  });
});

describe('token list', () => {
  it('defines every token in contracts/design-tokens.md', () => {
    const expected = [...Object.keys(ROLES), ...NON_COLOUR_TOKENS];
    expect([...tokens.keys()].sort()).toEqual([...expected].sort());
  });

  it('puts the space scale on 4 px steps', () => {
    for (const step of SPACE_STEPS) {
      expect(tokens.get(`--tp-space-${step}`)).toBe(`${step * SPACE_UNIT_PX}px`);
    }
  });

  it('turns every motion duration to zero for members who prefer reduced motion', () => {
    const reduced = css.slice(css.indexOf('prefers-reduced-motion'));
    expect(reduced).toContain('--tp-motion-duration-short: 0ms');
    expect(reduced).toContain('--tp-motion-duration-medium: 0ms');
  });
});
