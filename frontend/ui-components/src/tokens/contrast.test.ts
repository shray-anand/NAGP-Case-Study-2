// WCAG contrast of the design tokens (data-model.md section 8, FR-034, SC-009).
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';

const css = readFileSync(new URL('./tokens.css', import.meta.url), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '');

const tokens = new Map<string, string>();
for (const match of css.matchAll(/(--tp-[a-z0-9-]+)\s*:\s*([^;]+);/g)) {
  tokens.set(match[1]!, match[2]!.trim());
}

/** The statuses with a background and text token (specs/003-habits-activity-logging contracts/ui-components.md). */
const STATUSES = ['done', 'missed', 'unlogged', 'active', 'completed', 'archived'] as const;

/** tp-trend-chart's series colours, one per activity type (specs/006-insights-manager-view contracts/ui-components.md). */
const TREND_SERIES = [1, 2, 3, 4, 5].map((n) => `--tp-color-trend-${n}`);

/** Every colour token and its single role (data-model.md section 8 token roles). */
const ROLES: Record<string, 'text' | 'graphic' | 'background' | 'decorative'> = {
  '--tp-color-text': 'text',
  '--tp-color-text-muted': 'text',
  '--tp-color-on-primary': 'text',
  '--tp-color-danger': 'text',
  '--tp-color-primary': 'graphic',
  '--tp-color-success': 'graphic',
  '--tp-color-surface': 'background',
  '--tp-color-surface-raised': 'background',
  '--tp-color-border': 'decorative',
  '--tp-color-streak-active': 'text',
  '--tp-color-streak-muted': 'text',
  // specs/005-challenges-leaderboards-badges contracts/ui-components.md.
  '--tp-color-leaderboard-own-team': 'background',
  '--tp-color-badge-earned': 'text',
  '--tp-color-badge-locked': 'text',
  // specs/006-insights-manager-view contracts/ui-components.md.
  ...Object.fromEntries(TREND_SERIES.map((name) => [name, 'graphic' as const])),
  '--tp-color-trend-grid': 'decorative',
  '--tp-color-trend-axis-text': 'text',
  '--tp-color-trend-withheld': 'graphic',
  ...Object.fromEntries(
    STATUSES.flatMap((status) => [
      [`--tp-color-status-${status}`, 'background' as const],
      [`--tp-color-status-${status}-text`, 'text' as const],
    ]),
  ),
};

/** The contrast pairs and their minimums: 4.5:1 for text, 3:1 for graphics (WCAG 1.4.3, 1.4.11). */
const PAIRS: Array<[string, string, number]> = [
  ['--tp-color-text', '--tp-color-surface', 4.5],
  ['--tp-color-text', '--tp-color-surface-raised', 4.5],
  ['--tp-color-text-muted', '--tp-color-surface', 4.5],
  ['--tp-color-text-muted', '--tp-color-surface-raised', 4.5],
  ['--tp-color-on-primary', '--tp-color-primary', 4.5],
  ['--tp-color-danger', '--tp-color-surface', 4.5],
  ['--tp-color-primary', '--tp-color-surface', 3],
  ['--tp-color-success', '--tp-color-surface', 3],
  // Every status text on its own background (WCAG AA, FR-032).
  ...STATUSES.map((status): [string, string, number] => [`--tp-color-status-${status}-text`, `--tp-color-status-${status}`, 4.5]),
  // tp-streak's text on the card (specs/004-event-pipeline-streaks contracts/ui-components.md).
  ['--tp-color-streak-active', '--tp-color-surface', 4.5],
  ['--tp-color-streak-muted', '--tp-color-surface', 4.5],
  // tp-leaderboard's own-team row: its text on the highlight (specs/005 contracts/ui-components.md).
  ['--tp-color-text', '--tp-color-leaderboard-own-team', 4.5],
  ['--tp-color-text-muted', '--tp-color-leaderboard-own-team', 4.5],
  // tp-badge's earned and locked text on the card (specs/005 contracts/ui-components.md).
  ['--tp-color-badge-earned', '--tp-color-surface', 4.5],
  ['--tp-color-badge-locked', '--tp-color-surface', 4.5],
  // tp-trend-chart: series and the withheld hatching are graphics (WCAG 1.4.11), axis labels are
  // text (specs/006-insights-manager-view contracts/ui-components.md).
  ...TREND_SERIES.map((name): [string, string, number] => [name, '--tp-color-surface', 3]),
  ['--tp-color-trend-withheld', '--tp-color-surface', 3],
  ['--tp-color-trend-axis-text', '--tp-color-surface', 4.5],
];

function hexToRgb(value: string): [number, number, number] {
  const hex = value.replace('#', '');
  const full = hex.length === 3 ? [...hex].map((c) => c + c).join('') : hex;
  if (!/^[0-9a-f]{6}$/i.test(full)) {
    throw new Error(`Colour tokens must be #rgb or #rrggbb, got "${value}"`);
  }
  return [0, 2, 4].map((i) => parseInt(full.slice(i, i + 2), 16)) as [number, number, number];
}

function luminance(value: string): number {
  const [r, g, b] = hexToRgb(value).map((channel) => {
    const c = channel / 255;
    return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  }) as [number, number, number];
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

export function contrast(a: string, b: string): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x) as [number, number];
  return (light + 0.05) / (dark + 0.05);
}

describe('design token contrast', () => {
  it.each(PAIRS)('%s on %s reaches %d:1', (foreground, background, minimum) => {
    const fg = tokens.get(foreground);
    const bg = tokens.get(background);
    expect(fg, `${foreground} is defined`).toBeDefined();
    expect(bg, `${background} is defined`).toBeDefined();
    expect(contrast(fg!, bg!)).toBeGreaterThanOrEqual(minimum);
  });

  it('gives every colour token exactly one role', () => {
    const colourTokens = [...tokens.keys()].filter((name) => name.startsWith('--tp-color-'));
    expect(colourTokens.filter((name) => !(name in ROLES))).toEqual([]);
    expect(Object.keys(ROLES).filter((name) => !tokens.has(name))).toEqual([]);
  });

  it('keeps the trend gridlines lighter than every series colour, so the data stays in front', () => {
    const grid = luminance(tokens.get('--tp-color-trend-grid')!);
    for (const name of [...TREND_SERIES, '--tp-color-trend-withheld']) {
      expect(grid, `--tp-color-trend-grid is lighter than ${name}`).toBeGreaterThan(luminance(tokens.get(name)!));
    }
  });

  it('computes known WCAG ratios', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(21, 5);
    expect(contrast('#777777', '#ffffff')).toBeCloseTo(4.48, 2);
  });
});

describe('token list', () => {
  it('defines every token in data-model.md section 8', () => {
    const expected = [
      ...Object.keys(ROLES),
      '--tp-font-family-base',
      ...['sm', 'md', 'lg', 'xl'].map((s) => `--tp-font-size-${s}`),
      '--tp-font-weight-regular',
      '--tp-font-weight-bold',
      '--tp-font-line-height-base',
      ...Array.from({ length: 8 }, (_, i) => `--tp-space-${i + 1}`),
      '--tp-size-ring-sm',
      '--tp-size-ring-md',
      '--tp-size-ring-lg',
      '--tp-size-ring-stroke',
      '--tp-radius-sm',
      '--tp-radius-md',
      '--tp-radius-full',
      '--tp-elevation-1',
      '--tp-elevation-2',
    ];
    expect([...tokens.keys()].sort()).toEqual([...expected].sort());
  });

  it('puts the space scale on 4 px steps', () => {
    for (let i = 1; i <= 8; i++) {
      expect(tokens.get(`--tp-space-${i}`)).toBe(`${i * 4}px`);
    }
  });
});
