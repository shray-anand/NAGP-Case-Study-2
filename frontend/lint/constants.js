// The numbers and file patterns the frontend lint rules use (specs/009-ui-makeover-standards
// contracts/frontend-conventions.md rules 1 to 6).

/** Rule 1: the most lines a route page (`+page.svelte`, `+layout.svelte`, `+error.svelte`) may have. */
export const ROUTE_PAGE_MAX_LINES = 150;

/** Rule 2: the most lines any other source file may have. */
export const SOURCE_FILE_MAX_LINES = 200;

/** Rule 6: the numbers that are never magic. */
export const ALLOWED_NUMBERS = [-1, 0, 1, 2];

/** Route pages, held to the shorter limit. */
export const ROUTE_PAGES = ['**/routes/**/+page.svelte', '**/routes/**/+layout.svelte', '**/routes/**/+error.svelte'];

/** Test files: exempt from the length limits only (clarification 2). */
export const TEST_FILES = ['**/*.test.ts', '**/*.spec.tsx', '**/src/tests/**'];

/** Tooling files: exempt from the length limits only, like tests. */
export const TOOLING_FILES = [
  '*.config.{js,ts}',
  '*.config.*.{js,ts}',
  'eslint.*.js',
  'vitest-setup.ts',
  'scripts/**',
  'lint/**',
];

/** Where types, interfaces and enums may be declared (rule 3; hand-written `.d.ts` files are exempt). */
export const TYPE_FILES = ['**/types.ts', '**/*.d.ts'];

/** Where named constants may be declared (rule 4), and where magic numbers are allowed (rule 6). */
export const CONSTANT_FILES = ['**/constants.ts', '**/constants.js'];

/** Where user-facing text lives (rule 4): the app's `messages/` and each component's `messages.ts`. */
export const MESSAGE_FILES = ['**/messages.ts', '**/messages/*.ts'];

/** Never linted: generated and built files (clarification 2). */
export const GENERATED_FILES = [
  '**/src/lib/api/generated/**',
  '**/src/components.d.ts',
  '**/.svelte-kit/**',
  '**/.stencil/**',
  '**/dist/**',
  '**/www/**',
  '**/build/**',
  '**/loader/**',
];

/** Rule 5: attributes whose value is user-facing text, so never a literal. */
export const TEXT_ATTRIBUTES = 'aria-label|placeholder|title|alt|label|heading';

/** Rule 9: calls that fetch, poll or watch, never made from a `.svelte` file. */
export const TIMER_AND_FETCH_CALLS = 'fetch|setTimeout|setInterval';
