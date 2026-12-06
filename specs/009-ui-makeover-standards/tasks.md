---
description: "Task list for slice 10: UI makeover and frontend code standards"
---
# Tasks: UI Makeover and Frontend Code Standards

* [ ] 

**Prerequisites**: plan.md, spec.md, research.md, data-model.md, contracts/, quickstart.md

**Tests**: required by the spec: a spec test per library component (FR-014), the contrast test
(FR-016), one axe-core check per page (SC-002), the lint rules proved to fail (User Story 3), and no
drop in behaviour checks (FR-028, SC-006).

**Organization**: by user story. Paths: `frontend/ui-components/` (library, "LIB") and
`frontend/web/` (app, "WEB") as written in full below.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: US1 to US5 from spec.md

---

## Phase 1: Setup

**Purpose**: tooling, the test strategy spike and the migration guard rail.

- [X] T001 Add the pinned development dependencies from research R1: `eslint`, `@eslint/js`, `typescript-eslint`, `globals` and `prettier` in the root `package.json`; `eslint-plugin-svelte`, `svelte-eslint-parser`, `prettier-plugin-svelte` and `axe-core` in `frontend/web/package.json`; `@fontsource-variable/schibsted-grotesk` in `frontend/ui-components/package.json`. Then run `npm install` to update `package-lock.json`
- [X] T002 Spike R2: set `extras.experimentalSlotFixes: true` in `frontend/ui-components/stencil.config.ts`, add `frontend/web/src/tests/setup.ts` calling `defineCustomElements()` and list it in `test.setupFiles` in `frontend/web/vite.config.ts`. Then prove that a throwaway scoped component with a slotted native `<button>` renders inside a Svelte page test, is found by `getByRole`, and that Svelte updates to the slotted button survive. Record the outcome in `specs/009-ui-makeover-standards/research.md` R2 (keep the plan, or switch to the contract-style fallback) and delete the throwaway component
- [X] T003 [P] Create the shared ESLint rules in `frontend/eslint.base.js` exactly as `contracts/frontend-conventions.md` rules 1–6, 9, 13 and 14 and research R7 list them, all at `error`. Exempt `**/*.test.ts`, `**/*.spec.tsx` and `src/tests/**` from `max-lines` only, and exempt the hand-written declaration files (`**/*.d.ts`, such as `svelte-elements.d.ts` and `app.d.ts`) from the type-declaration selector only (rule 3). Ignore `src/lib/api/generated/**`, `components.d.ts`, `.svelte-kit/`, `dist/`, `www/` and `build/` entirely
- [X] T004 [P] Create `frontend/eslint.legacy.js` exporting the list of every existing file the lint step covers (sources, tests and tooling files in both workspaces) that does not yet follow the rules, and make `frontend/eslint.base.js` ignore those files. Each later task that rewrites a file removes it from this list; T085 checks that the list is empty
- [X] T005 [P] Create `frontend/web/eslint.config.js` (base, plus `eslint-plugin-svelte` and `svelte-eslint-parser` for `.svelte`) and `frontend/ui-components/eslint.config.js` (base, plus JSX for `.tsx`)
- [X] T006 [P] Create `frontend/.prettierrc.json` (`printWidth` 120, `singleQuote`, `trailingComma: all`, `prettier-plugin-svelte`) and `frontend/.prettierignore` (generated files, `dist`, `www`, `build`, the legacy files)
- [X] T007 Extend the `lint` scripts in `frontend/web/package.json` and `frontend/ui-components/package.json` to run `eslint .` and `prettier --check .` before `svelte-check` and `tsc`. Then confirm that `npm run lint` passes from the repository root
- [X] T008 [P] Add `frontend/web/src/tests/a11y.ts` exporting `expectNoSeriousViolations(container)`, which runs axe-core with `color-contrast` disabled (jsdom can't measure it, R11) and fails on `serious` or `critical` issues

---

## Phase 2: Foundational

**Purpose**: tokens, shared app core and the generic library components every page needs.

**⚠️ CRITICAL**: no page is rebuilt until this phase is complete.

### Tokens and foundation

- [X] T009 Rewrite `frontend/ui-components/src/tokens/tokens.css` with every name, value and role in `contracts/design-tokens.md`. Keep every existing name, add the new ones, add the `@font-face` for Schibsted Grotesk (`font-display: swap`) and the size-adjusted local fallback face (R5), and zero the motion durations under `prefers-reduced-motion: reduce`
- [X] T010 Copy the latin variable `woff2` from `@fontsource-variable/schibsted-grotesk` to `dist/fonts/` and `www/fonts/` through the `copy` entries in `frontend/ui-components/stencil.config.ts`, and export `./foundation.css` and `./fonts/*` in `frontend/ui-components/package.json`
- [X] T011 Create `frontend/ui-components/src/tokens/foundation.css`: element defaults (body on `--tp-color-surface`, headings with the type scale, links, the focus ring with `--tp-color-focus`, tabular numerals utility, reduced-motion reset) and the layout classes `tp-page`, `tp-stack`, `tp-cluster` and `tp-measure` (R8). Copy it to `dist/` and `www/` like `tokens.css`, and import it in `frontend/web/src/routes/+layout.svelte` right after `tokens.css`, so the pages rebuilt in Phase 3 already have it
- [X] T012 Extend `frontend/ui-components/src/tokens/contrast.test.ts` with every pair in `contracts/design-tokens.md` "Contrast pairs checked". Re-run the colour-vision separation check with trend colour 3 at `#218A88`; if a pair fails, adjust that value in `tokens.css` and `contracts/design-tokens.md` together
- [X] T013 [P] Extend `frontend/web/src/tests/token-usage.test.ts`:

  - also scan `frontend/ui-components/src/**/*.css` (excluding `tokens.css`), inline `style` attributes in `.svelte` markup, and `style` objects and SVG presentation attributes (`fill`, `stroke`, `stroke-width`) in the library's `.tsx`;
  - flag literal durations, easings and `z-index` values;
  - flag the patterns FR-005 bans: `text-transform: uppercase` and any `gradient(`.

  Literals inside `@media` conditions stay allowed (conventions rule 7)
- [X] T014 [P] Add `frontend/web/src/tests/file-headers.test.ts` and `frontend/ui-components/src/tokens/file-headers.test.ts`: every non-generated `.ts`, `.tsx`, `.svelte` and `.css` file outside the legacy list starts with a comment (FR-026, rule 13)

### App core

- [X] T015 [P] Create `frontend/web/src/lib/core/types.ts` with `AreaState` ([data-model.md](data-model.md) `AreaState`) and the `AsyncArea` interface, and `frontend/web/src/lib/core/constants.ts` with the app-wide constants. Include `GENERIC_ERROR`'s message key; its text goes to `messages/common.ts`
- [X] T016 [P] Create `frontend/web/src/lib/messages/common.ts`, `auth.ts`, `habits.ts`, `challenges.ts`, `analytics.ts` and `admin.ts`: frozen objects as in [data-model.md](data-model.md) §4 Message. Move every user-facing string from the current pages, `lib/*.ts` and `lib/components/*.svelte` into them, keeping each wording that a test asserts
- [X] T017 Create `frontend/web/src/lib/core/errors.ts` with `toMessage(error)`, the one mapping of `ApiProblem` and `GENERIC_ERROR` to text (FR-024), plus `frontend/web/src/tests/errors.test.ts`
- [X] T018 Create `frontend/web/src/lib/core/area.svelte.ts` implementing `AsyncArea<T>` ([data-model.md](data-model.md) `AsyncArea.state`, `AsyncArea.value`, `AsyncArea.message` and the transitions in §2), plus `frontend/web/src/tests/area.test.ts` covering every transition, including that the value is kept during a reload
- [X] T019 Split `frontend/web/src/lib/api/client.ts` into `http.ts` (request, `ApiProblem`), `constants.ts` (every API path), `types.ts` (schema aliases), and `identity.ts`, `habit.ts`, `tracking.ts`, `challenge.ts` and `insight.ts` in `frontend/web/src/lib/api/`, each at most 200 lines. Update every import in `src/` and `src/tests/`, and keep the four API client tests (`api-client.test.ts`, `habit-api-client.test.ts`, `challenge-api-client.test.ts` and `insight-api-client.test.ts`) passing with only their import paths changed
- [X] T020 [P] Split `frontend/web/src/lib/session.svelte.ts` into `frontend/web/src/lib/session/session.svelte.ts`, `claims.ts`, `constants.ts` (`STORAGE_KEY`) and `types.ts`. Update the imports and keep `session.test.ts` and `guards.test.ts` passing
- [X] T021 [P] Move `frontend/web/src/lib/navigation.ts` to `frontend/web/src/lib/navigation/links.ts`, with `constants.ts` (the links, with labels from `messages/common.ts`) and `types.ts` (`NavLink`). Keep `navigation.test.ts` passing
- [X] T022 [P] Move `dates.ts` and `return-to.ts` into `frontend/web/src/lib/core/`, with their constants in `core/constants.ts`, and update the imports

### Generic library components (scoped, R2; APIs in contracts/ui-components.md)

- [X] T023 [P] Create `frontend/ui-components/src/utils/keyboard.ts` (roving tabindex: arrows, Home, End), `utils/constants.ts` and `utils/types.ts`, each with a unit test under `utils/`
- [X] T024 [P] Create `tp-button` in `frontend/ui-components/src/components/tp-button/`: `tp-button.tsx`, `.css`, `types.ts`, `constants.ts` and `tp-button.spec.tsx`. Cover each variant and size, a slotted `<button type="submit">` submitting its form, and a slotted `<a>`
- [X] T025 [P] Create `tp-form-field` in `frontend/ui-components/src/components/tp-form-field/` (tsx, css, `types.ts`, `messages.ts` for "required", spec). The spec covers the label's `for`, the `aria-describedby` and `aria-invalid` set on the slotted control from `hint` and `error`, and the required text
- [X] T026 [P] Create `tp-form-layout` in `frontend/ui-components/src/components/tp-form-layout/` (tsx, css, `types.ts`, spec), with `columns` 1 or 2 and the `actions` slot last
- [X] T027 [P] Create `tp-section` in `frontend/ui-components/src/components/tp-section/` (tsx, css, `types.ts`, `messages.ts`, spec). The spec covers the four `state` values, `aria-busy`, the `role="status"` unavailable text, `tpRetry` and the `empty` and `actions` slots
- [X] T028 [P] Create `tp-page-header` in `frontend/ui-components/src/components/tp-page-header/` (tsx, css, `types.ts`, spec), covering the `h1`, `lead` and the `actions` slot
- [X] T029 [P] Create `tp-empty-state` in `frontend/ui-components/src/components/tp-empty-state/` (tsx, css, `types.ts`, spec), covering `message` and the `action` slot
- [X] T030 [P] Create `tp-confirm-dialog` in `frontend/ui-components/src/components/tp-confirm-dialog/` (tsx, css, `types.ts`, `messages.ts`, spec). The spec covers `showModal` on `open`, `tpConfirm`, `tpCancel` on Escape and on a backdrop click, focus returning to the opener, and `tone="danger"`
- [X] T031 Add the seven components' typings to `frontend/ui-components/src/svelte-elements.d.ts` and their tags to `frontend/web/src/tests/components-registered.test.ts`

**Checkpoint**: tokens, core and generic components ready; pages can be rebuilt story by story.

---

## Phase 3: User Story 1 - Member checks in from the week ribbon (Priority: P1) 🎯 MVP

**Goal**: the ribbon is the only logging control on the dashboard, the habit list and the habit page,
with today's logging behaviour unchanged.

**Independent Test**: log today for three habits from the dashboard; the stored statuses, band and
streak match the old behaviour; keyboard-only logging works; a 503 keeps the status and offers a
retry (spec User Story 1).

### Tests for User Story 1

- [X] T032 [P] [US1] Write `frontend/ui-components/src/components/tp-week-ribbon/tp-week-ribbon.spec.tsx`. Cover:

  - the 7 days with today last;
  - `RibbonDay.status` marks, each distinct without colour;
  - `RibbonDay.selectable` false rendering an `aria-disabled` day that arrows still reach, announced with `unavailable-label`, which opens no action row;
  - the `RibbonDay.band` start, middle and end segments;
  - `RibbonDay.isToday` labelled with `today-label`;
  - the selected day defaulting to today, so Done and Missed are visible;
  - `aria-pressed` on the stored status;
  - `tpLog`, `tpSelectDay` and `tpRetry`;
  - `pending-day` disabling the action row;
  - `message` shown in `role="alert"`;
  - `read-only` (every day reachable and announced, no action row);
  - arrow, Home, End and Enter navigation;
  - no transition under reduced motion.

  All fields as defined in [data-model.md](data-model.md) §1 RibbonDay
- [X] T033 [P] [US1] Write `frontend/web/src/tests/ribbon.test.ts` for `habits/ribbon.ts`. Cover `RibbonDay.date` for `[today − 6, today]`, `RibbonDay.status` from entries, `RibbonDay.selectable` (logging window, day before creation, inactive habit), `RibbonDay.band` for runs of 1, 2 and 7 done days and a run that started before the window (cut at the window's first day: `start` if the next day is done, otherwise `none`), and `RibbonDay.isToday`, all per [data-model.md](data-model.md) §1
- [X] T034 [P] [US1] Write `frontend/web/src/tests/day-logger.test.ts`. Cover `DayLogger.pendingDay` during a request, a 2xx replacing the entry and calling the `onLogged` callback once, a 503 setting `DayLogger.message` and `DayLogger.canRetry`, retry replaying `DayLogger.lastAttempt`, a 409 calling the reload callback with the problem's detail, and any other error going through `toMessage`, all per [data-model.md](data-model.md) §3

### Implementation for User Story 1

- [X] T035 [P] [US1] Create `frontend/ui-components/src/components/tp-week-ribbon/types.ts` (`RibbonDay` per [data-model.md](data-model.md) §1, event detail types), `constants.ts` (day count 7, mark sizes as token names) and `messages.ts` (Done, Missed, Retry, Today, Not available, the day announcement)
- [X] T036 [US1] Implement `frontend/ui-components/src/components/tp-week-ribbon/tp-week-ribbon.tsx` and `tp-week-ribbon.css` per `contracts/ui-components.md` and research R3, each at most 200 lines, using `utils/keyboard.ts`. Then make T032 pass
- [X] T037 [US1] Add `tp-week-ribbon`'s typing to `frontend/ui-components/src/svelte-elements.d.ts` and its tag to `frontend/web/src/tests/components-registered.test.ts`
- [X] T038 [P] [US1] Create `frontend/web/src/lib/habits/constants.ts`, `types.ts` and `ribbon.ts` (building `RibbonDay[]` per [data-model.md](data-model.md) §1). Then make T033 pass
- [X] T039 [US1] Create `frontend/web/src/lib/habits/day-logger.svelte.ts` per [data-model.md](data-model.md) §3 (`DayLogger.pendingDay`, `DayLogger.message`, `DayLogger.canRetry`, `DayLogger.lastAttempt`, and the `onLogged` and `reload` callbacks it is given), using `api/tracking.ts` and `core/errors.ts`. It starts no watch itself. Then make T034 pass
- [X] T040 [P] [US1] Move streak loading and watching from `frontend/web/src/lib/streaks.ts` into `frontend/web/src/lib/streaks/load.ts`, `watch.ts`, `constants.ts` (`WATCH_INTERVAL_MS`, `WATCH_TIMEOUT_MS`) and `types.ts`, then delete `lib/streaks.ts`. Keep `streaks.test.ts` passing with only its imports changed
- [X] T041 [P] [US1] Move challenge progress watching and the leaderboard mapping from `frontend/web/src/lib/challenges.ts` into `frontend/web/src/lib/challenges/watch.ts`, `leaderboard.ts`, `constants.ts` and `types.ts`, and its text helpers (`dayCount`, `progressText`, `ownTeamLine`) into `frontend/web/src/lib/messages/challenges.ts`. Then delete `lib/challenges.ts`, keeping `challenges.test.ts` passing with only its imports changed
- [X] T042 [US1] Create `frontend/web/src/lib/pages/dashboard-state.svelte.ts` (`DashboardState`: account, today, streaks and challenges as `AsyncArea`s, one `DayLogger` per habit whose `onLogged` starts the streak and challenge progress watches, as the dashboard does today, `dispose()`) per `contracts/app-structure.md`
- [X] T043 [US1] Rebuild `frontend/web/src/routes/(app)/+page.svelte` (at most 150 lines). It opens with today's date as the `tp-page-header` heading and "`<n>` of `<m>` logged" as its lead, then each habit as `tp-habit-card` with `tp-week-ribbon` in its default slot, then challenges in a `tp-section`. Remove it from `frontend/eslint.legacy.js`
- [X] T044 [US1] Update `frontend/web/src/tests/dashboard.test.ts` to the new markup without removing any behaviour check (Done and Missed through the ribbon's action row, retry, conflict, streak watch, challenges), and add `expectNoSeriousViolations`
- [X] T045 [P] [US1] Create `frontend/web/src/lib/habits/filters.ts`, moving the habit filter functions out of `lib/url-filters.ts`, and `frontend/web/src/lib/pages/habit-list-state.svelte.ts` (`HabitListState`: habits, streaks and the ribbon week's entries; filters; a `DayLogger` per habit, with no watch after a log, as today)
- [X] T046 [US1] Rebuild `frontend/web/src/routes/(app)/habits/+page.svelte` on `HabitListState`, with `tp-page-header`, the filters, and `tp-habit-card` plus `tp-week-ribbon`. Update `frontend/web/src/tests/habits-list.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T047 [US1] Create `frontend/web/src/lib/pages/habit-detail-state.svelte.ts` (`HabitDetailState`: habit, week, history and streak; `log` through a `DayLogger` whose `onLogged` starts the streak watch, as today; `archive`, `complete` with `tp-confirm-dialog` confirmation) and rebuild `frontend/web/src/routes/(app)/habits/[habitId]/+page.svelte`, using a read-only ribbon for archived habits (FR-011). Update `frontend/web/src/tests/habit-detail.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T048 [US1] Delete `frontend/web/src/lib/components/DayLogControls.svelte` and confirm nothing imports it

**Checkpoint**: the check-in works end to end with the ribbon (quickstart §5 steps 1–4).

---

## Phase 4: User Story 2 - Every page shares one visual identity (Priority: P1)

**Goal**: every remaining page and every existing component carries the new identity, with
consistent states and copy.

**Independent Test**: visit every page in FR-008 as a member, a manager and administrator at desktop
width and 360 px; each follows FR-001 to FR-008, and the withheld team figures still read as withheld.

### Existing components restyled (FR-013: tag, properties, events and slots unchanged)

- [X] T049 [P] [US2] Restyle `tp-status-badge` with the new status tokens, and move its labels to `frontend/ui-components/src/components/tp-status-badge/messages.ts` and its types to `types.ts`. Its spec keeps passing
- [X] T050 [P] [US2] Restyle `tp-streak` (`--tp-color-streak-active`, tabular numerals), with `messages.ts` and `types.ts` in `frontend/ui-components/src/components/tp-streak/`. Its spec keeps passing
- [X] T051 [P] [US2] Restyle `tp-habit-card` without a box (hierarchy through type and spacing), moving `VISIBILITY_LABELS` to `messages.ts` and the types to `types.ts` in `frontend/ui-components/src/components/tp-habit-card/`. Its spec keeps passing
- [X] T052 [P] [US2] Restyle `tp-progress-ring` and `tp-progress-card`, each with `messages.ts`, `types.ts` and `constants.ts` in its folder under `frontend/ui-components/src/components/`. Their specs keep passing
- [X] T053 [P] [US2] Restyle `tp-leaderboard` (own-team row on `--tp-color-leaderboard-own-team`, tabular numerals) and `tp-badge`, each with `messages.ts`, `types.ts` and `constants.ts` in its folder under `frontend/ui-components/src/components/`. Their specs keep passing
- [X] T054 [P] [US2] Split `frontend/ui-components/src/components/tp-trend-chart/tp-trend-chart.tsx` into the component, `scales.ts`, `paths.ts`, `legend.tsx`, `constants.ts`, `types.ts` and `messages.ts`, each at most 200 lines, then restyle it. `tp-trend-chart.spec.tsx` keeps passing
- [X] T055 [US2] Remove the eight existing components' files from `frontend/eslint.legacy.js` and fix any remaining rule violations in `frontend/ui-components/src/components/`

### App shell

- [X] T056 [US2] Create `frontend/web/src/lib/navigation/components/AppShell.svelte` (brand, `linksFor(role)` navigation collapsing behind a "Menu" disclosure below 40rem with `aria-expanded` and `aria-controls`, account name and sign out) per research R10. Then reduce `frontend/web/src/routes/+layout.svelte` to the imports of `tokens.css` and `foundation.css` plus `AppShell`. Update `frontend/web/src/tests/layout.test.ts` (same checks, plus the disclosure and axe)
- [X] T057 [P] [US2] Rebuild `frontend/web/src/routes/+error.svelte` with `tp-page-header` and a `tp-empty-state` linking home, using text from `messages/common.ts`. Add `expectNoSeriousViolations` to the error-page case in `frontend/web/src/tests/layout.test.ts`

### Habit pages not covered by US1

- [X] T058 [P] [US2] Create `frontend/web/src/lib/pages/new-habit-form.svelte.ts` (`NewHabitForm`: fields, field errors, `submit()`) and rebuild `frontend/web/src/routes/(app)/habits/new/+page.svelte` with `tp-form-layout`, `tp-form-field` around native controls, and `tp-button`. Update its tests (same checks, plus axe) and remove the page from the legacy list
- [X] T059 [P] [US2] Create `frontend/web/src/lib/pages/team-habits-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/habits/team/+page.svelte`. Update `frontend/web/src/tests/team-habits.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T060 [P] [US2] Create `frontend/web/src/lib/pages/history-state.svelte.ts` (history filters from `habits/filters.ts`) and rebuild `frontend/web/src/routes/(app)/habits/history/+page.svelte`. Update `frontend/web/src/tests/history.test.ts` (same checks, plus axe) and remove the page from the legacy list

### Challenges

- [X] T061 [P] [US2] Create `frontend/web/src/lib/challenges/filters.ts` (moved from `url-filters.ts`) and `frontend/web/src/lib/pages/challenge-list-state.svelte.ts`. Rebuild `frontend/web/src/routes/(app)/challenges/+page.svelte`, update `frontend/web/src/tests/challenges-list.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T062 [P] [US2] Create `frontend/web/src/lib/pages/challenge-detail-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/challenges/[challengeId]/+page.svelte` (joining shows its result only after the service confirms it; one motion moment on joining, none with reduced motion). Update `frontend/web/src/tests/challenge-detail.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T063 [P] [US2] Create `frontend/web/src/lib/pages/badges-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/challenges/badges/+page.svelte`. Update `frontend/web/src/tests/badges.test.ts` (same checks, plus axe) and remove the page from the legacy list

### Analytics and the manager view

- [X] T064 [US2] Create `frontend/web/src/lib/analytics/filters.ts` (moved from `url-filters.ts`), `series.ts` (moved from `lib/analytics.ts`, with its strings in `messages/analytics.ts`), `constants.ts` and `types.ts`. Map `LoadState`'s `forbidden` to `unavailable` with the forbidden message per [data-model.md](data-model.md) §2 `AreaState`. Then delete `lib/analytics.ts` and `lib/url-filters.ts`, keeping `analytics.test.ts` and `url-filters.test.ts` passing with only their imports changed
- [X] T065 [US2] Move `AnalyticsFilterControls.svelte` and `TeamFigureSummary.svelte` to `frontend/web/src/lib/analytics/components/`, at most 200 lines each, with text from messages and controls in `tp-form-field`
- [X] T066 [P] [US2] Create `frontend/web/src/lib/pages/analytics-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/analytics/+page.svelte`. Update `frontend/web/src/tests/analytics-page.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T067 [P] [US2] Create `frontend/web/src/lib/pages/team-view-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/manager/+page.svelte`, keeping the withheld treatment and showing no individual figure (constitution I). Update `frontend/web/src/tests/manager-page.test.ts` and `manager-guard.test.ts` (same checks, plus axe) and remove the page from the legacy list

### Administration and sign-in

- [X] T068 [P] [US2] Rebuild `frontend/web/src/routes/(app)/admin/+page.svelte` with `tp-page-header` and links to the three admin pages. Update its cases in `frontend/web/src/tests/admin-challenges.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T069 [P] [US2] Create `frontend/web/src/lib/admin/constants.ts`, `types.ts` and `frontend/web/src/lib/pages/admin-users-state.svelte.ts`. Rebuild `frontend/web/src/routes/(app)/admin/users/+page.svelte` with `tp-confirm-dialog` for role and status changes, update `frontend/web/src/tests/admin-users.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T070 [P] [US2] Create `frontend/web/src/lib/pages/admin-teams-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/admin/teams/+page.svelte`. Update `frontend/web/src/tests/admin-teams.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T071 [P] [US2] Create `frontend/web/src/lib/pages/admin-challenges-state.svelte.ts` and rebuild `frontend/web/src/routes/(app)/admin/challenges/+page.svelte` with `tp-confirm-dialog` for deletes. Update `frontend/web/src/tests/admin-challenges.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T072 [P] [US2] Create `frontend/web/src/lib/pages/sign-in-form.svelte.ts` and rebuild `frontend/web/src/routes/(public)/signin/+page.svelte` with native `email` and `password` inputs (`autocomplete="username"` and `"current-password"`) inside `tp-form-field`, submitting with Enter (FR-018). Update `frontend/web/src/tests/signin.test.ts` (same checks, plus axe) and remove the page from the legacy list
- [X] T073 [P] [US2] Create `frontend/web/src/lib/pages/register-form.svelte.ts` and rebuild `frontend/web/src/routes/(public)/register/+page.svelte` (`autocomplete="new-password"`). Update `frontend/web/src/tests/register.test.ts` (same checks, plus axe) and remove the page from the legacy list

**Checkpoint**: every page in FR-008 is redesigned (quickstart §5 step 5).

---

## Phase 5: User Story 3 - Contributor works in a frontend built to a written standard (Priority: P1)

**Goal**: the conventions are written, every rule is on for every file, and the rules are proven to
fail.

**Independent Test**: `npm run lint` passes; each rule in `contracts/frontend-conventions.md` marked
as enforced by a rule or test fails on a fixture that breaks it.

- [X] T074 [P] [US3] Write `frontend/web/src/tests/lint-rules.test.ts`, which runs ESLint's Node API with `frontend/web/eslint.config.js` on in-memory fixtures. Expect one error each for:

  - a 151-line route page;
  - a 201-line module;
  - an inline `interface`;
  - a `const MAX_ITEMS = 5` outside `constants.ts`;
  - raw markup text and a literal `aria-label`;
  - a magic number;
  - `fetch` and `setTimeout` in a `.svelte` file;
  - `export let`;
  - an import of `svelte/store`;
  - a missing return type on an export.

  Also expect zero errors for a fixture that follows the rules
- [X] T075 [P] [US3] Write `frontend/ui-components/src/tokens/lint-rules.test.ts`, which does the same for `.tsx` with `frontend/ui-components/eslint.config.js` (JSX text, an inline type, a literal string property default outside `messages.ts`)
- [X] T076 [P] [US3] Add `frontend/web/src/tests/no-duplicates.test.ts`: no `GENERIC_ERROR` or `ApiProblem`-to-text mapping outside `src/lib/core/` (and `src/lib/api/http.ts`, which builds the problems), and no `'loading' | 'ready'` union outside `src/lib/core/types.ts` (SC-005)
- [X] T077 [US3] Move any remaining `lib/` modules (`activity-types.ts`, `habits.ts`, `teams.ts`) into their feature folders with `constants.ts` and `types.ts`, then delete the old files and remove them from the legacy list
- [X] T078 [US3] Bring every remaining test file and tooling file into line with every rule except the length limits (clarification 2): the app's `src/tests/*.ts`, the library's `*.spec.tsx` and `*.test.ts`, `frontend/web/vite.config.ts`, `frontend/web/scripts/vitest.mjs`, `frontend/ui-components/stencil.config.ts` and the three ESLint configs. Shared test values go to `frontend/web/src/tests/constants.ts` and the library's `src/tests/constants.ts`, test types to a `types.ts` beside them; every file gets its header comment. No check is removed or weakened (FR-028). Remove each file from the legacy list
- [X] T079 [US3] Add the "Svelte and Stencil conventions" section to `CLAUDE.md` after "CDK conventions", with the content of `contracts/frontend-conventions.md` and `contracts/app-structure.md`'s layout in brief (FR-019)

**Checkpoint**: the standard is written and enforced (quickstart §2).

---

## Phase 6: User Story 4 - Contributor builds pages from library components (Priority: P2)

**Goal**: every reusable component is previewable in every state, and the app keeps no copies.

**Independent Test**: open the library preview, see all 16 components in every state; the app has no
second copy of any of them.

- [X] T080 [US4] Add preview entries for the eight new components, each in every state (ribbon with a band, a missed day, a pending day, an error and read-only; section in all four states; the dialog in both tones), to `frontend/ui-components/src/index.html`, and restyle the preview page with `foundation.css`
- [X] T081 [US4] Delete `frontend/web/src/lib/components/ErrorSummary.svelte` and `FormField.svelte` (and the folder, if empty) after confirming no imports remain. Extend `frontend/web/src/tests/no-duplicates.test.ts` to fail if `src/lib/**/components/` contains a page header, section, empty state, dialog, button or form-field component

---

## Phase 7: User Story 5 - Evaluator sees the redesign in the walkthrough (Priority: P3)

**Goal**: current screenshots of every redesigned page in the docs.

**Independent Test**: each screenshot matches the running app.

- [X] T082 [US5] Create `docs/walkthrough/screenshots/README.md`, a checklist naming each page in FR-008 with the role, state and widths (1440 px and 360 px) to capture (R11)
- [ ] T083 [US5] Capture the screenshots from the AWS deployment (the `AppUrl` output, after `npm run deploy -w @teampulse/aws`; decided 2026-12-06 in place of the Compose stack) into `docs/walkthrough/screenshots/`, named as the checklist says
- [ ] T084 [US5] After T083, on the AWS deployment: link the screenshots from the walkthrough sections of `README.md` (the "register → create an Activity → …" and challenges walkthroughs), replacing any description of the old look

---

## Phase 8: Polish & Cross-Cutting Concerns

- [X] T085 Empty `frontend/eslint.legacy.js` (delete it and its import from `frontend/eslint.base.js`) and run `npm run lint` from the root with no errors (SC-004)
- [X] T086 Update CLAUDE.md's "Commands" (the lint step now runs ESLint and Prettier; `npx eslint <file>` and `npx prettier --write <file>` for one file), its "Repository status" (slice 10 built), the `#lib/*` import examples under "Node workspaces" (`#lib/session.svelte.ts` and `#lib/components/FormField.svelte` no longer exist) and its stack list (the slice 10 development pins from research R1)
- [X] T087 Run quickstart §1, §3, §4 and §6: build, lint and test pass; in the test files that existed at `35baa21`, the test-case count is at least 369 and the `expect` count at least 1030 (quickstart §3; checks moved into a new file under R2's fallback are listed in R2 and added back); the duplicate greps return nothing; `docker compose run --rm smoke all` passes; `git diff 35baa21 --stat -- backend contracts infra` is empty
- [ ] T088 Run quickstart §5 in a browser (check-in timing, retry, keyboard, reduced motion, 360 px and 200% zoom for every page and role, only first-party requests and a font under 100 KB, password-manager autofill, a long habit and challenge name at 360 px). Also review every page against FR-005 and FR-007: no all-caps labels, labels above headings, identical card grids or arrows on buttons; copy in sentence case and active voice, one name per action, errors that say what to do and empty states that name the next action. Record any fix as a follow-up task in this file

---

## Dependencies & Execution Order

- **Setup (Phase 1)**: T002 (spike) gates every component and page test task; T003–T007 come before
  any rewrite, because rewritten files leave the legacy list as they land.
- **Foundational (Phase 2)**: needs Setup. T009 → T010/T011 → T012; T015 → T017 → T018; T019 before
  any page; T023 before T036.
- **US1 (Phase 3)**: needs Phase 2. The MVP.
- **US2 (Phase 4)**: needs Phase 2. It can run beside US1, except that T056 (layout) and the habit
  pages assume US1's `habits/` modules.
- **US3 (Phase 5)**: needs US1 and US2 done, because the rules cover every file. T074–T076 can be
  written earlier. T078 comes after the page tasks, which rewrite most page tests first.
- **US4 (Phase 6)**: needs Phase 2 and the ribbon (T036). T081 needs every page migrated.
- **US5 (Phase 7)**: needs US1 and US2.
- **Polish**: last. T085 needs every legacy entry removed.

## Parallel Examples

```text
# Phase 2, generic components (different folders):
T024 tp-button   T025 tp-form-field   T026 tp-form-layout   T027 tp-section
T028 tp-page-header   T029 tp-empty-state   T030 tp-confirm-dialog

# US1 tests first, together:
T032 ribbon spec   T033 ribbon mapping test   T034 DayLogger test

# US2, existing components and independent pages:
T049–T054 (one component each)
T058–T063, T066–T073 (one page and its state class each)
```

## Implementation Strategy

1. **MVP**: Phases 1–3. The dashboard, habit list and habit page check in through the ribbon on the
   new tokens and `foundation.css` (imported in T011), while other pages still use the old markup (still working, on the new tokens).
2. **Identity complete**: Phase 4, page by page. Each page lands with its test green and leaves the
   legacy list.
3. **Standard locked**: Phase 5 and T085. The legacy list empties and every rule applies everywhere.
4. **Library and docs**: Phases 6 and 7, then the polish checks.
