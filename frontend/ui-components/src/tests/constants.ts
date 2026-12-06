// Values for the library's own tests (conventions rule 4): WCAG thresholds, the colour maths behind
// the token checks, and the token roles and pairs (contracts/design-tokens.md, FR-016).
import type { ColourRole, ContrastPair, LintFixture, Matrix3 } from './types';

/** WCAG 1.4.3: text against its background. */
export const TEXT_CONTRAST = 4.5;

/** WCAG 1.4.11: graphics and focus indicators against their background. */
export const GRAPHIC_CONTRAST = 3;

/** The statuses with a background and a text token. */
export const STATUSES = ['done', 'missed', 'unlogged', 'active', 'completed', 'archived'] as const;

/** tp-trend-chart's series colours, one per activity type. */
export const TREND_SERIES = ['1', '2', '3', '4', '5'].map((n) => `--tp-color-trend-${n}`);

/** The least OKLab distance (×100) between two trend colours with full colour vision (R9). */
export const TREND_SEPARATION_FULL = 22;

/** The least OKLab distance (×100) between two trend colours under protanopia and deuteranopia (R9). */
export const TREND_SEPARATION_DEFICIENT = 12;

/** Every colour token and its single role. */
export const ROLES: Readonly<Record<string, ColourRole>> = {
  '--tp-color-text': 'text',
  '--tp-color-text-muted': 'text',
  '--tp-color-on-primary': 'text',
  '--tp-color-danger': 'text',
  '--tp-color-primary': 'graphic',
  '--tp-color-success': 'graphic',
  '--tp-color-focus': 'graphic',
  '--tp-color-surface': 'background',
  '--tp-color-surface-raised': 'background',
  '--tp-color-border': 'decorative',
  '--tp-color-streak-band': 'decorative',
  '--tp-color-streak-band-edge': 'graphic',
  '--tp-color-streak-active': 'text',
  '--tp-color-streak-muted': 'text',
  '--tp-color-leaderboard-own-team': 'background',
  '--tp-color-badge-earned': 'text',
  '--tp-color-badge-locked': 'text',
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

/** The grounds text and graphics sit on: the page and the raised surfaces (dialogs, inputs). */
const GROUNDS = ['--tp-color-surface', '--tp-color-surface-raised'];

/** Every contrast pair the tokens must meet (contracts/design-tokens.md "Contrast pairs checked"). */
export const PAIRS: readonly ContrastPair[] = [
  ...Object.entries(ROLES)
    .filter(
      ([name, role]) => role === 'text' && !name.startsWith('--tp-color-status-') && name !== '--tp-color-on-primary',
    )
    .flatMap(([name]) => GROUNDS.map((ground): ContrastPair => [name, ground, TEXT_CONTRAST])),
  ...Object.entries(ROLES)
    .filter(([, role]) => role === 'graphic')
    .flatMap(([name]) => GROUNDS.map((ground): ContrastPair => [name, ground, GRAPHIC_CONTRAST])),
  ['--tp-color-on-primary', '--tp-color-primary', TEXT_CONTRAST],
  ...STATUSES.map((status): ContrastPair => [
    `--tp-color-status-${status}-text`,
    `--tp-color-status-${status}`,
    TEXT_CONTRAST,
  ]),
  ['--tp-color-text', '--tp-color-leaderboard-own-team', TEXT_CONTRAST],
  ['--tp-color-text-muted', '--tp-color-leaderboard-own-team', TEXT_CONTRAST],
];

/** Every token the library defines besides colours (contracts/design-tokens.md). */
export const NON_COLOUR_TOKENS: readonly string[] = [
  '--tp-font-family-base',
  ...['sm', 'md', 'lg', 'lead', 'xl', 'display'].map((size) => `--tp-font-size-${size}`),
  ...['regular', 'medium', 'bold'].map((weight) => `--tp-font-weight-${weight}`),
  '--tp-font-line-height-base',
  '--tp-font-line-height-tight',
  '--tp-measure',
  ...['1', '2', '3', '4', '5', '6', '7', '8', '10', '12', '16'].map((step) => `--tp-space-${step}`),
  ...['ring-sm', 'ring-md', 'ring-lg', 'ring-stroke', 'ribbon-day', 'ribbon-mark', 'page-max', 'nav-collapse'].map(
    (size) => `--tp-size-${size}`,
  ),
  '--tp-size-focus-ring',
  '--tp-size-hairline',
  '--tp-size-trend-line',
  '--tp-size-trend-marker-outline',
  ...['sm', 'md', 'full'].map((radius) => `--tp-radius-${radius}`),
  '--tp-elevation-1',
  '--tp-elevation-2',
  '--tp-motion-duration-short',
  '--tp-motion-duration-medium',
  '--tp-motion-easing',
  '--tp-z-menu',
  '--tp-z-dialog',
];

/** The space scale's steps, each 4 px times its number. */
export const SPACE_STEPS: readonly number[] = [1, 2, 3, 4, 5, 6, 7, 8, 10, 12, 16];

/** Pixels per space step. */
export const SPACE_UNIT_PX = 4;

/** Black on white, the largest WCAG ratio. */
export const MAX_CONTRAST = 21;

/** #777777 on white, a known ratio just under 4.5:1. */
export const GREY_ON_WHITE_CONTRAST = 4.48;

/** Digits compared when checking a computed ratio. */
export const RATIO_PRECISION = 2;

/** sRGB transfer function: the linear segment's threshold and slope, and the curve's offset, scale and exponent. */
export const SRGB = { threshold: 0.04045, slope: 12.92, offset: 0.055, scale: 1.055, exponent: 2.4 } as const;

/** WCAG relative luminance weights of linear red, green and blue. */
export const LUMINANCE_WEIGHTS = [0.2126, 0.7152, 0.0722] as const;

/** The flare WCAG adds to both luminances. */
export const CONTRAST_FLARE = 0.05;

/** The largest 8-bit channel value. */
export const CHANNEL_MAX = 255;

/** Hex digits per channel, and the radix. */
export const HEX = { digits: 2, radix: 16, channels: [0, 2, 4] } as const;

/** Protanopia over linear RGB (Viénot, Brettel and Mollon 1999). */
export const PROTANOPIA: Matrix3 = [
  [0.11238, 0.88762, 0],
  [0.11238, 0.88762, 0],
  [0.00401, -0.00401, 1],
];

/** Deuteranopia over linear RGB (Viénot, Brettel and Mollon 1999). */
export const DEUTERANOPIA: Matrix3 = [
  [0.29275, 0.70725, 0],
  [0.29275, 0.70725, 0],
  [-0.02234, 0.02234, 1],
];

/** Linear RGB to LMS cone responses (Ottosson's OKLab). */
export const OKLAB_LMS: Matrix3 = [
  [0.4122214708, 0.5363325363, 0.0514459929],
  [0.2119034982, 0.6806995451, 0.1073969566],
  [0.0883024619, 0.2817188376, 0.6299787005],
];

/** Cube-rooted LMS to OKLab L, a and b. */
export const OKLAB_LAB: Matrix3 = [
  [0.2104542553, 0.793617785, -0.0040720468],
  [1.9779984951, -2.428592205, 0.4505937099],
  [0.0259040371, 0.7827717662, -0.808675766],
];

/** OKLab distances are compared ×100. */
export const OKLAB_SCALE = 100;

/** The roving-tabindex tests' group: a week of days, as in tp-week-ribbon. */
export const ROVING_GROUP_SIZE = 7;

/** Text the component specs render: sample data, not the library's own text. */
export const SAMPLE_TEXT = Object.freeze({
  save: 'Save',
  createHabit: 'Create habit',
  newHabit: 'New habit',
  newHabitPath: '/habits/new',
  habitsPath: '/habits',
  email: 'Email',
  emailHint: 'Your work email.',
  emailError: 'Enter an email address.',
  password: 'Password',
  needed: 'needed',
  signInFailed: 'Email or password is incorrect.',
  markup: '<img src=x>',
  today: 'Today',
  allHabits: 'All habits',
  twoHabits: 'Two habits',
  noHabits: 'No habits yet.',
  genericError: 'Something went wrong. Try again.',
  habits: 'Habits',
  habitsLead: 'Log each day as it happens.',
  deleteQuestion: 'Delete this challenge?',
  deleteConsequence: 'Members lose their progress.',
  deleteChallenge: 'Delete challenge',
  drinkWater: 'Drink water',
  notSaved: "Couldn't save. Try again.",
});

/** The ribbon specs' week, oldest first: today is the last day. */
export const RIBBON_WEEK: readonly string[] = Object.freeze([
  '2026-11-24',
  '2026-11-25',
  '2026-11-26',
  '2026-11-27',
  '2026-11-28',
  '2026-11-29',
  '2026-11-30',
]);

/** A component fixture: the header, the imports and a class whose body is `body`. */
function component(body: string, before = ''): string {
  return [
    '// A lint fixture.',
    "import { Component, Prop, h, type VNode } from '@stencil/core';",
    "import { fixtureMessages as m } from './messages';",
    before,
    '/** A fixture. */',
    "@Component({ tag: 'tp-fixture' })",
    'export class TpFixture {',
    "  /** The fixture's label. */",
    body,
    '',
    '  /** Renders the fixture. */',
    '  render(): VNode {',
    '    return <p>{this.label}</p>;',
    '  }',
    '}',
    '',
  ].join('\n');
}

/** Each library convention the lint step enforces in `.tsx`, broken once, and a component that follows them (T075). */
export const LINT_FIXTURES: readonly LintFixture[] = [
  {
    name: 'JSX text',
    filePath: 'src/components/tp-fixture/tp-fixture.tsx',
    code: component('  @Prop() label: string = m.label;').replace('<p>{this.label}</p>', '<p>Hello</p>'),
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'an inline type',
    filePath: 'src/components/tp-fixture/tp-fixture.tsx',
    code: component('  @Prop() label: string = m.label;', "export type Size = 'sm' | 'md';\n"),
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'a literal text default outside messages.ts',
    filePath: 'src/components/tp-fixture/tp-fixture.tsx',
    code: component("  @Prop() label: string = 'Close';").replace(
      "import { fixtureMessages as m } from './messages';\n",
      '',
    ),
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'a component that follows the rules',
    filePath: 'src/components/tp-fixture/tp-fixture.tsx',
    code: component('  @Prop() label: string = m.label;'),
    ruleId: null,
  },
];

/** The dates every tp-trend-chart spec series covers. */
export const TREND_DATES: readonly string[] = ['2026-03-10', '2026-03-11', '2026-03-12', '2026-03-13'];

/** Named value lists for tp-trend-chart spec series, one value per TREND_DATES date; 'w' is withheld. */
export const TREND_VALUES = Object.freeze({
  counting: [1, 2, 3, 4],
  flat: [1, 1, 1, 1],
  firstWithheld: ['w', 2, 3, 4],
  tens: [10, 20, 30, 40],
  tensSecondWithheld: [10, 'w', 30, 40],
  tensWithGap: [10, null, 30, 40],
  tensGapEndingAtZero: [10, null, 30, 0],
  allGaps: [null, null, null, null],
  oneThenGaps: [1, null, null, null],
  percentWithGap: [67, null, 70, 4],
  percentMixed: [67, 'w', null, 0],
  halves: [50, 50, 50, 50],
  halving: [100, 50, 25, 0],
  fiveToEight: [5, 6, 7, 8],
  peakNine: [3, 9, 7, 1],
  oddDays: [1, 3, 5, 6],
  countingWithGap: [1, null, 3, 4],
  countingSecondWithheld: [1, 'w', 3, 4],
  withheldThenGap: [1, 'w', 4, null],
} satisfies Record<string, ReadonlyArray<number | null | 'w'>>);

/** Six colour indexes, one past the most series a chart draws. */
export const SIX_COLOUR_INDEXES: readonly number[] = [1, 2, 3, 4, 5, 1];

/** The most series tp-trend-chart draws (FR-013). */
export const MAX_SERIES = 5;

/** Decimal digits a geometry check matches to. */
export const CLOSE_DIGITS = 5;

/** The 30-day range of the date-label spec: its first day and its length. */
export const LONG_RANGE_START = '2026-03-01';
export const LONG_RANGE_DAYS = 30;

/** Milliseconds in a day. */
export const MS_PER_DAY = 86_400_000;

/** The characters of a YYYY-MM-DD date in an ISO timestamp. */
export const ISO_DATE_LENGTH = 10;

/** The prefix "url(#" of a pattern fill reference. */
export const URL_PREFIX_LENGTH = 5;

/** The participants of a ranked team in the leaderboard spec: the minimum group size. */
export const RANKED_PARTICIPANTS = 3;

/** Text the component specs pass in as content and attributes. */
export const SPEC_TEXT = Object.freeze({
  habitName: 'Drink water',
  hydration: 'Hydration',
  done: 'Done',
  description: 'Eight glasses',
  goal: 'Weekly goal',
});
