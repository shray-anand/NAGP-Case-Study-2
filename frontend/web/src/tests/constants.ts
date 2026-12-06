// Shared values for the app's tests (conventions rule 4): the scoped library components that
// every page test registers (research R2).
import type { DuplicateRule, LintFixture } from './types.ts';
import { defineCustomElement as defineButton } from '@teampulse/ui-components/components/tp-button.js';
import { defineCustomElement as defineConfirmDialog } from '@teampulse/ui-components/components/tp-confirm-dialog.js';
import { defineCustomElement as defineEmptyState } from '@teampulse/ui-components/components/tp-empty-state.js';
import { defineCustomElement as defineFormField } from '@teampulse/ui-components/components/tp-form-field.js';
import { defineCustomElement as defineFormLayout } from '@teampulse/ui-components/components/tp-form-layout.js';
import { defineCustomElement as definePageHeader } from '@teampulse/ui-components/components/tp-page-header.js';
import { defineCustomElement as defineSection } from '@teampulse/ui-components/components/tp-section.js';
import { defineCustomElement as defineWeekRibbon } from '@teampulse/ui-components/components/tp-week-ribbon.js';

/** The define functions of the library's scoped components, registered by `setup.ts`. */
export const SCOPED_COMPONENTS: readonly (() => void)[] = [
  defineButton,
  defineFormField,
  defineFormLayout,
  defineSection,
  definePageHeader,
  defineEmptyState,
  defineConfirmDialog,
  defineWeekRibbon,
];

/** Axe rules jsdom can't evaluate (research R11). */
export const A11Y_DISABLED_RULES: readonly string[] = ['color-contrast'];

/** The axe impacts that fail a page test (SC-002). */
export const A11Y_FAILING_IMPACTS: readonly string[] = ['serious', 'critical'];

/** The CSS named colours (CSS Color 4), except the keywords that carry no colour value. */
export const NAMED_COLOURS: readonly string[] = `aliceblue antiquewhite aqua aquamarine azure beige bisque black
blanchedalmond blue blueviolet brown burlywood cadetblue chartreuse chocolate coral cornflowerblue cornsilk
crimson cyan darkblue darkcyan darkgoldenrod darkgray darkgreen darkgrey darkkhaki darkmagenta darkolivegreen
darkorange darkorchid darkred darksalmon darkseagreen darkslateblue darkslategray darkslategrey darkturquoise
darkviolet deeppink deepskyblue dimgray dimgrey dodgerblue firebrick floralwhite forestgreen fuchsia gainsboro
ghostwhite gold goldenrod gray green greenyellow grey honeydew hotpink indianred indigo ivory khaki lavender
lavenderblush lawngreen lemonchiffon lightblue lightcoral lightcyan lightgoldenrodyellow lightgray lightgreen
lightgrey lightpink lightsalmon lightseagreen lightskyblue lightslategray lightslategrey lightsteelblue
lightyellow lime limegreen linen magenta maroon mediumaquamarine mediumblue mediumorchid mediumpurple
mediumseagreen mediumslateblue mediumspringgreen mediumturquoise mediumvioletred midnightblue mintcream
mistyrose moccasin navajowhite navy oldlace olive olivedrab orange orangered orchid palegoldenrod palegreen
paleturquoise palevioletred papayawhip peachpuff peru pink plum powderblue purple rebeccapurple red rosybrown
royalblue saddlebrown salmon sandybrown seagreen seashell sienna silver skyblue slateblue slategray slategrey
snow springgreen steelblue tan teal thistle tomato turquoise violet wheat white whitesmoke yellow yellowgreen`.split(
  /\s+/,
);

/** A colour written as a literal: hex, a colour function or a named colour. */
export const COLOUR_LITERAL = new RegExp(
  `#[0-9a-f]{3,8}\\b|\\b(?:rgba?|hsla?|hwb|lab|lch|oklab|oklch|color)\\(|\\b(?:${NAMED_COLOURS.join('|')})\\b`,
  'i',
);

/** The properties the space, font, radius, elevation and stroke tokens cover. */
export const TOKEN_PROPERTIES =
  /^(?:margin|padding|gap|row-gap|column-gap|inset|font-size|font|border-radius|box-shadow|stroke-width|(?:margin|padding|inset)-[a-z-]+|border-[a-z-]+-radius)$/;

/** A non-zero length, such as 16px, 1.5rem or 2em, or a bare stroke width. Zero needs no token. */
export const LENGTH_LITERAL = /(?<![\w-])(?:\d*\.)?\d*[1-9]\d*(?:px|rem|em|pt|pc|ch|ex|vh|vw|vmin|vmax|cm|mm|in)?\b/i;

/** The properties that carry motion, whose durations and easings the motion tokens cover. */
export const MOTION_PROPERTIES = /^(?:transition|animation)(?:-[a-z-]+)?$/;

/** A literal duration or easing, such as 200ms, 1.2s, ease-out or cubic-bezier(…). */
export const MOTION_LITERAL =
  /(?<![\w-])(?:\d*\.)?\d+m?s\b|\b(?:ease|ease-in|ease-out|ease-in-out|linear)\b|cubic-bezier\(|steps\(/i;

/** A literal stacking order. */
export const Z_INDEX_LITERAL = /(?<![\w-])-?\d+\b/;

/** What FR-005 rules out: all-caps text and gradient washes. */
export const BANNED_STYLE = /text-transform\s*:\s*uppercase|gradient\(/i;

/** The app's sources and the library's, relative to this folder. */
export const STYLE_ROOTS: readonly string[] = ['..', '../../../ui-components/src'];

/** The one file allowed literal values (rule 7). */
export const TOKEN_FILE = 'tokens.css';

/** The ribbon tests' today, and creation times as local timestamps (the app reads them locally). */
export const RIBBON_TODAY = '2026-11-30';
export const CREATED_LONG_AGO = '2026-10-01T12:00:00';
export const CREATED_YESTERDAY = '2026-11-29T12:00:00';

/** A 409's detail, as Event Tracking sends for a habit that is no longer active. */
export const CONFLICT_DETAIL = 'This habit is archived.';

/** One line more than a route page may have (conventions rule 1). */
export const ROUTE_PAGE_OVER_LIMIT = 151;

/** One line more than any other source file may have (conventions rule 2). */
export const SOURCE_FILE_OVER_LIMIT = 201;

/** A Svelte file's header comment, for the lint fixtures. */
const SVELTE_HEADER = '<!-- A lint fixture. -->\n';

/** A module's header comment, for the lint fixtures. */
const TS_HEADER = '// A lint fixture.\n';

/** A file of `lines` lines: the header, then filler. */
function linesOf(header: string, filler: string, lines: number): string {
  return header + Array.from({ length: lines - 1 }, () => filler).join('\n') + '\n';
}

/** Each convention the app's lint step enforces, broken once, and a file that follows them all (T074). */
export const LINT_FIXTURES: readonly LintFixture[] = [
  {
    name: 'a 151-line route page',
    filePath: 'src/routes/fixture/+page.svelte',
    code: linesOf(SVELTE_HEADER, '<br />', ROUTE_PAGE_OVER_LIMIT),
    ruleId: 'max-lines',
  },
  {
    name: 'a 201-line module',
    filePath: 'src/lib/fixture/long.ts',
    code: linesOf(TS_HEADER, '// Filler.', SOURCE_FILE_OVER_LIMIT),
    ruleId: 'max-lines',
  },
  {
    name: 'an inline interface',
    filePath: 'src/lib/fixture/inline.ts',
    code: `${TS_HEADER}export interface Thing {\n  id: string;\n}\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'a named constant outside constants.ts',
    filePath: 'src/lib/fixture/named.ts',
    code: `${TS_HEADER}export const MAX_ITEMS = 5;\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'raw markup text',
    filePath: 'src/lib/fixture/Text.svelte',
    code: `${SVELTE_HEADER}<p>Hello</p>\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'a literal aria-label',
    filePath: 'src/lib/fixture/Label.svelte',
    code: `${SVELTE_HEADER}<nav aria-label="Main"></nav>\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'a magic number',
    filePath: 'src/lib/fixture/magic.ts',
    code: `${TS_HEADER}export function triple(value: number): number {\n  return value * 3;\n}\n`,
    ruleId: '@typescript-eslint/no-magic-numbers',
  },
  {
    name: 'fetch in a .svelte file',
    filePath: 'src/lib/fixture/Fetch.svelte',
    code: `${SVELTE_HEADER}<script lang="ts">\n  void fetch('/api');\n</script>\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'setTimeout in a .svelte file',
    filePath: 'src/lib/fixture/Timer.svelte',
    code: `${SVELTE_HEADER}<script lang="ts">\n  setTimeout(() => undefined, 0);\n</script>\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'export let',
    filePath: 'src/lib/fixture/Legacy.svelte',
    code: `${SVELTE_HEADER}<script lang="ts">\n  export let value: string;\n</script>\n\n{value}\n`,
    ruleId: 'no-restricted-syntax',
  },
  {
    name: 'an import of svelte/store',
    filePath: 'src/lib/fixture/store.ts',
    code: `${TS_HEADER}import { writable } from 'svelte/store';\n\nexport const count = writable(0);\n`,
    ruleId: 'no-restricted-imports',
  },
  {
    name: 'a missing return type on an export',
    filePath: 'src/lib/fixture/untyped.ts',
    code: `${TS_HEADER}export function twice(value: number) {\n  return value * 2;\n}\n`,
    ruleId: '@typescript-eslint/explicit-module-boundary-types',
  },
  {
    name: 'a component that follows the rules',
    filePath: 'src/lib/fixture/Good.svelte',
    code: `${SVELTE_HEADER}<script lang="ts">\n  import { commonMessages as m } from '#lib/messages/common.ts';\n\n  let { count }: { count: number } = $props();\n  const doubled = $derived(count * 2);\n</script>\n\n<p aria-label={m.retry}>{doubled}</p>\n`,
    ruleId: null,
  },
];

/** What exists once only (SC-005, T076): each pattern, and the files under src/ where it may appear. */
export const DUPLICATE_RULES: readonly DuplicateRule[] = [
  { name: 'the generic error', pattern: /\bGENERIC_ERROR\b/, allowedIn: ['lib/core/', 'lib/api/http.ts'] },
  { name: 'an ApiProblem-to-text mapping', pattern: /\.displayMessage\b/, allowedIn: ['lib/core/'] },
  {
    name: "a 'loading' | 'ready' union",
    pattern: /'(loading|ready|unavailable|empty)'\s*\|\s*'(loading|ready|unavailable|empty)'/,
    allowedIn: ['lib/core/types.ts'],
  },
];

/** The source folders the no-duplicates scan reads, under src/. */
export const DUPLICATE_SCAN_ROOTS: readonly string[] = ['lib', 'routes'];

/** Milliseconds in a minute and in a day, for timestamps relative to now. */
export const MS_PER_MINUTE = 60_000;
export const MS_PER_DAY = 86_400_000;

/** How long a test session stays valid, in minutes. */
export const SESSION_MINUTES = 60;

/** The HTTP status of a successful read, which the app's own constants don't name. */
export const OK_STATUS = 200;

/** The page size the list operations use by default. */
export const DEFAULT_PAGE_SIZE = 20;

/** How long ago a test habit was created, in days. */
export const HABIT_AGE_DAYS = 30;

/** How long a test waits for a dropped late answer to have had its chance to land. */
export const SETTLE_MS = 20;

/** The page size the app reads whole lists with (MAX_PAGE_SIZE in lib/api). */
export const FULL_PAGE_SIZE = 100;

/** The default history range's first day, relative to today (30 days, today included). */
export const LAST_30_DAYS_START = -29;

/** The default analytics range's first day for "last 7 days", relative to today. */
export const LAST_7_DAYS_START = -6;

/** Yesterday's place on the week ribbon, counted from the end (today is the last day). */
export const YESTERDAY_INDEX = -2;

/** The position of the options argument in a watchStreak call. */
export const WATCH_OPTIONS_ARG = 3;

/** Long after a watch has settled: no more reads may happen by then. */
export const LONG_AFTER_MS = 5000;

/** The analytics page fixture's streak and best streak for its first activity type. */
export const FIRST_TYPE_STREAK = 3;
export const FIRST_TYPE_BEST_STREAK = 7;

/** App component names that would copy a library component (T081): the library owns these. */
export const LIBRARY_COMPONENT_COPY =
  /(PageHeader|Section|EmptyState|ConfirmDialog|Dialog|Button|FormField|FormLayout|ErrorSummary)\.svelte$/;
