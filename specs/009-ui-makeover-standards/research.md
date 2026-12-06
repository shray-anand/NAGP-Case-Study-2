# Research: UI Makeover and Frontend Code Standards

Each entry: **Decision**, **Rationale**, **Alternatives considered**. Versions checked against the
npm registry on 2026-12-05.

## R1. New pins

**Decision**: development dependencies only, exact versions.

| Package | Version | Workspace | Use |
| --- | --- | --- | --- |
| `eslint` | 10.16.0 | root | lint runner (flat config) |
| `@eslint/js` | 10.0.1 | root | recommended rules |
| `typescript-eslint` | 8.74.0 | root | TS parser and rules; supports TS `<6.1.0`, so 6.0.3 works |
| `eslint-plugin-svelte` | 3.24.1 | web | Svelte rules; peer `eslint ^10` |
| `svelte-eslint-parser` | 1.13.0 | web | parses `.svelte` |
| `globals` | 17.15.0 | root | browser globals |
| `prettier` | 3.10.2 | root | formatting check |
| `prettier-plugin-svelte` | 4.2.0 | web | formats `.svelte` |
| `axe-core` | 4.14.1 | web | accessibility checks in page tests (SC-002) |
| `@fontsource-variable/schibsted-grotesk` | 5.3.0 | ui-components | the font files (OFL) |

**Rationale**: no runtime dependency changes; the static build stays as it is.
**Alternatives**: Stylelint for CSS literals (the existing token scan already does this, R7);
`vitest-axe` (a wrapper over axe-core that adds nothing we need).

## R2. How library components render: scoped for the new ones, shadow for the existing eight

**Decision**: the new generic components (`tp-page-header`, `tp-section`, `tp-empty-state`,
`tp-confirm-dialog`, `tp-button`, `tp-form-field`, `tp-form-layout`) and `tp-week-ribbon` use
Stencil's `scoped: true`: light DOM with scoped CSS. The existing eight keep `shadow: true`. The
library sets `extras.experimentalSlotFixes: true` so Svelte can update slotted children of scoped
components. The app's Vitest setup registers the library (`defineCustomElements`), so pages render
the real components in tests.

**Rationale**:
- Password managers, browser autofill and Enter-to-submit work only on native controls in the
  document's own tree (FR-018).
- `for`, `aria-describedby` and `aria-labelledby` references don't cross a shadow root, so a label
  or error text inside a shadow root can't name a control outside it.
- The app's 262 page tests find controls by role and name ("Done", "Retry"). Light DOM keeps them
  findable, so tests change only where markup changes (FR-028).
- Changing the existing eight to scoped would gain nothing and risk their contracts (FR-013).

**Risk and fallback**: Stencil rendering in jsdom is the plan's main unknown. The first task (T002) is
a spike: render a throwaway scoped component with a slotted native `<button>` in a page test, since
`tp-button` and `tp-week-ribbon` don't exist yet. If that is unreliable, page tests
treat library components as contracts (set properties, dispatch their events), and the click and
keyboard checks move into the library's spec tests. Either way, the number of behaviour checks
stays the same (SC-006); a check moved into a new library spec under the fallback is listed here
with its old and new location, so the quickstart count can add it back.

**Spike outcome (T002, 2026-12-05)**: the plan holds. A throwaway scoped component with a slotted
native `<button>`, `{#if}` block and changing text rendered inside a Svelte page test in jsdom: Stencil
moved the slotted nodes into the component's body, `getByRole` found the button, and Svelte's updates
to the text, the attribute and the `{#if}` block all survived. One adjustment: `src/tests/setup.ts`
registers only the scoped components (through their per-component `defineCustomElement`), not the
whole library. Registering the eight shadow components made Svelte set their properties instead of
attributes, which broke 80 existing checks that read them as contracts. The registration test runs
in its own Vitest project without the setup file, so it still starts from an empty registry. No
check moved to a library spec.

**Alternatives**: shadow DOM with `formAssociated` and `ElementInternals` (autofill across a shadow
root is still unreliable, and IDREFs still don't cross it); CSS classes instead of components (the
spec asks for components, FR-014).

## R3. The week ribbon

**Decision**: `tp-week-ribbon` is presentational: it renders days it is given and emits
`tpLog { day, status }` and `tpRetry`; the app performs the request.
- **Days**: 7 buttons in a roving-tabindex group (arrow keys, Home and End). Each is announced as
  "<weekday> <date>, <status>". A day the logging window doesn't allow stays in the group as an
  `aria-disabled` item, announced as not available, so keyboard users hear every day's status
  (User Story 1, scenario 5); it can't be selected. In `read-only` every day behaves this way.
- **Selection**: the selected day defaults to today. Below the strip, an action row "Done" /
  "Missed" (`aria-pressed` shows the stored status) logs the selected day. So "Done" is visible
  without a first click, as the existing buttons are.
- **Marks** (never colour alone, FR-010): done is a filled Pine disc with a check, missed a Plum ring
  with a slash, not logged a dashed ring, unavailable a small dot.
- **Band**: a Marigold strip behind runs of 2 or more consecutive done days, with a
  `--tp-color-streak-band-edge` outline. Marigold reaches only 1.93:1 on Glacier, so the band never
  carries meaning alone: the marks do (R9).
- **Pending and errors**: `pending-day` disables the action row while a request is in flight;
  `message` and `can-retry` show the service's outcome, so the 503 and 409 behaviour stays the same
  (FR-012).
- **Motion**: when a day turns done, the mark fills and the band extends in one 200 ms transition
  (`--tp-motion-duration-medium`); none with reduced motion.

**Rationale**: one control replaces `DayLogControls` (clarification 1). The request logic moves to a
reactive class in the app (`DayLogger`, R6), so the component stays free of API code.
**Alternatives**: a popover per day (more focus handling, worse at 360 px); one tap cycling through
states (ambiguous, and an accidental tap logs).

## R4. Text in library components

**Decision**: every visible or announced string in a library component is a property with an English
default in that component's `messages.ts`. The app passes its own strings from `#lib/messages` where
the wording is the app's (for example a section's unavailable text). Templates contain no literals.

**Rationale**: clarification 3; it keeps the components reusable and the lint rule simple (R7).

## R5. Fonts, type scale and the font file

**Decision**:
- The latin variable `woff2` (weights 400 to 900, 46.7 KB) is copied from
  `@fontsource-variable/schibsted-grotesk` to `dist/fonts/` by Stencil's `copy`.
- `tokens.css` declares the `@font-face` with `font-display: swap`, plus a fallback face on local
  Arial with `size-adjust` so the swap doesn't shift the layout.
- The app imports `tokens.css`, so Vite bundles the font into the app's own assets: no third-party
  request (SC-007).
- Type scale, from the classic scale in *The Elements of Typographic Style*: 14, 16 (body), 18,
  21, 24 and 36 px as rem. Body line height 1.5, headings 1.2, prose up to 68ch.
- Tabular numerals (`font-variant-numeric: tabular-nums`) on streaks, counts and figures.

**Alternatives**: Google Fonts (a third-party request); a second display face (the spec asks for one
family).

## R6. App structure and page state

**Decision**: feature folders under `src/lib/`, each with `constants.ts`, `types.ts` and small
single-purpose modules. Every page owns one reactive state class (`<page>-state.svelte.ts`) that
holds its areas: each area is an `AsyncArea<T>` with `state` (`loading`, `unavailable`, `empty`,
`ready`), `value` and `message`. The class starts loading in its constructor and stops its watches
in `dispose()`. The page creates it, calls `dispose` in `onDestroy` and only composes. The full
layout is in [contracts/app-structure.md](contracts/app-structure.md).

**Rationale**:
- Areas load and fail on their own, as slices 4 to 7 require. A blocking `+page.ts` load function
  would hold the whole page until its slowest area arrives.
- Classes test without rendering.
- The 23 copies of the error mapping become `toMessage(error)`, and the 7 copies of the area type
  become `AreaState` (FR-024).

**Alternatives**: SvelteKit `load` with streamed promises (the session lives in `sessionStorage`
and the 401 redirect lives in the client, so this would be a second path for both); Svelte stores
(not runes).

## R7. What the lint step enforces

**Decision**: one shared ESLint base at `frontend/eslint.base.js`, extended by `eslint.config.js` in
both workspaces. Prettier checks formatting, with `printWidth: 120` and single quotes to match the
current style. Every rule is an error (clarification 4). The rule-by-rule mapping is in
[contracts/frontend-conventions.md](contracts/frontend-conventions.md).
- `max-lines`: 150 for `+page.svelte` and `+layout.svelte`, 200 for every other source file. Test
  and tooling files are exempt from this rule only; generated files are ignored entirely.
- `no-restricted-syntax` selectors:
  - type, interface and enum declarations outside `types.ts` (hand-written `.d.ts` files exempt);
  - `SCREAMING_CASE` constants outside `constants.ts` and `messages.ts`;
  - text in markup (`SvelteText` and `JSXText` containing a letter);
  - literal `aria-label`, `placeholder`, `title`, `alt`, `label` and `heading` attributes.
- `@typescript-eslint/no-magic-numbers` outside `constants.ts`, ignoring -1, 0, 1 and 2.
- `svelte/valid-compile` and `svelte/no-reactive-reassign`. A Svelte 4 syntax ban (`export let`,
  `$:`, stores) through `no-restricted-syntax` and `no-restricted-imports` of `svelte/store`.
- The existing `token-usage.test.ts` scan grows to cover the library's CSS, inline `style`
  attributes, the library's SVG presentation attributes, durations, easings and z-index (FR-022),
  and flags `text-transform: uppercase` and gradients (FR-005).
- A new `file-headers.test.ts` in each workspace checks the opening comment (FR-026).

**Rationale**: what a rule or a scan can check, a rule or a scan checks. String literals in plain
`.ts` modules, such as API paths, can't be told apart from legitimate ones by a rule, so review
covers them, guided by the conventions.
**Alternatives**: Stylelint (a third tool for what the scan already does); warnings (refused by
clarification 4).

## R8. Shared layout primitives

**Decision**: the library ships `foundation.css` beside `tokens.css`. It holds element defaults
(body, headings, links, focus ring, reduced-motion reset) and a few layout classes (`tp-stack`,
`tp-cluster`, `tp-page`, `tp-measure`). The app imports both once, in `+layout.svelte`. Page
`<style>` blocks keep only layout specific to that page (FR-025).

**Rationale**: one place, inside the token owner, scanned by the same tests.

## R9. Final palette roles and contrast

**Decision**: one ground. `--tp-color-surface` becomes Glacier `#EEF3F6`, and
`--tp-color-surface-raised` becomes white, used only for dialogs, inputs and menus. "Hierarchy
from spacing" means no white panels on the page. Measured ratios on Glacier:
- Ink: 12.65
- Pine: 6.78 (white on Pine: 7.58)
- Plum: 8.06
- muted `#4B5671`: 6.55
- streak text `#8A5300`: 5.66
- band edge `#B06F0A`: 3.67
- Marigold: 1.93, so the band is never the only cue

Trend colour 3 changes from `#289F9D` (2.87 on Glacier) to `#4498A0` (3.01); the other four stay at
3.06 or more. The first proposal, `#218A88` (3.72), failed the colour-vision check when T012 ran it:
under simulated deuteranopia it came within 6.8 (OKLab ×100) of another series. No teal reaches 3:1
on Glacier and also keeps the old palette's margins (23 with full colour vision, 12.9 under
protanopia and deuteranopia); `#4498A0` gives 22.2, 13.3 and 12.2, the best of a search over every
hue. The check's thresholds are therefore 22 and 12, and marker shapes and legend labels still tell
the series apart. Every value is in [contracts/design-tokens.md](contracts/design-tokens.md), and the
library's contrast test is the gate (FR-016). It also re-runs the colour-vision separation check for
the changed trend colour.

## R10. Navigation at narrow widths

**Decision**: below 40rem the main navigation collapses behind a "Menu" disclosure button
(`aria-expanded`, `aria-controls`); the links are the same `linksFor(role)` list. The app shell is
route-specific (the layout's own component), not a library component.

**Alternatives**: a horizontal scrolling bar (breaks FR-017); a bottom tab bar (six links for
administrators don't fit at 360 px).

## R11. Behaviour checks and screenshots

**Decision**:
- **Baseline today**: the app has 262 test cases and 786 `expect` calls; the library has 107 cases
  and 244 calls. The quickstart recounts them in the test files that existed at `35baa21`, so the
  new tests this slice adds can't hide a lost check. A check that moves from an app test to a new
  library spec (R2's fallback) is listed in R2 and added back.
- **axe-core**: each page test runs axe-core once on the rendered page and fails on `serious` or
  `critical` issues. jsdom can't measure colour contrast; the token contrast test covers that.
- **Screenshots**: captured by hand from the Compose stack at 1440 px and 360 px into
  `docs/walkthrough/screenshots/`. A checklist names each page, role and state (FR-029).

**Alternatives**: Playwright screenshot automation (a browser dependency and a CI concern for 18
pages captured once).

## R12. System design and decision log

**Decision**: add **D35** (reusable UI lives in the library; new components are scoped and the
existing ones shadow; text arrives through properties) and update section 8 (Components). No other
section changes.
