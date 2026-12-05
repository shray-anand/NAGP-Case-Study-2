# Implementation Plan: UI Makeover and Frontend Code Standards

**Branch**: `009-ui-makeover-standards` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/009-ui-makeover-standards/spec.md`

## Summary

A frontend-only slice. The library gets the new identity and the reusable pieces; the app is rebuilt
on them to a written, lint-enforced standard. No backend, contract, route or smoke check changes.

| Part | What it delivers |
| --- | --- |
| **Tokens** | New palette on one Glacier ground, Schibsted Grotesk self-hosted, the classic type scale, motion and z-index scales, and `foundation.css` for element defaults and layout classes (R5, R8, R9) |
| **Library** | `tp-week-ribbon` plus seven generic components, all `scoped` so native controls, labels and autofill keep working; the existing eight restyled with unchanged APIs (R2, R3) |
| **App** | Feature folders with `constants.ts` and `types.ts`; one state class per page; `AsyncArea`, `toMessage` and `DayLogger` replace the copies; every page redesigned; route pages compose only (R6) |
| **Standards** | The conventions section in CLAUDE.md, ESLint and Prettier as errors, the token scan extended to the library, a file-header test (R7) |
| **Docs** | D35 and section 8 in the system design; walkthrough screenshots (R11, R12) |

## Technical Context

**Language/Version**: unchanged (TypeScript 6.0.3, Svelte 5.57 with SvelteKit 3.1.1, Stencil 4.45.2,
Node 26).

**Primary Dependencies**: development only, pinned in research R1: ESLint 10.16.0,
`typescript-eslint` 8.74.0, `eslint-plugin-svelte` 3.24.1, Prettier 3.10.2, axe-core 4.14.1,
`@fontsource-variable/schibsted-grotesk` 5.3.0. No runtime dependency is added.

**Storage**: none.

**Testing**: the existing Vitest suites. The app's test setup registers the library, and each page
test adds one axe-core check. The library adds spec tests per new component and extends the
contrast test. Baseline: 369 cases and 1030 `expect` calls, which must not go down (R11).

**Target Platform**: evergreen desktop and mobile browsers, served as static files by nginx and
CloudFront as today.

**Project Type**: the existing SPA and web-component library in the monorepo.

**Performance Goals**: the check-in takes under 20 s for three habits (SC-001); at most 100 KB of
added font, served from the app's origin (SC-007).

**Constraints**: WCAG 2.2 AA; usable from 360 px and at 200% zoom; reduced motion respected; no
behaviour change (FR-012, FR-027); existing component APIs frozen (FR-013).

**Scale/Scope**: 18 pages (FR-008), 8 restyled and 8 new components, about 60 app modules after the split,
and 2 workspaces under the new lint rules.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence |
| --- | --- | --- |
| **I. Privacy by Aggregation** | PASS | No API or data change. The team view still renders only what Insight returns; the withheld state keeps its own treatment (User Story 2, scenario 3). Navigation stays a convenience |
| **II. Service Autonomy** | PASS | No service touched |
| **III. Contract-First** | PASS | No API or event change. The UI contracts (tokens, components) are written in this phase, before code |
| **IV. Event-Driven Processing** | PASS | Unchanged; the app still watches streaks and progress after a log, as before |
| **V. Local–Cloud Parity** | PASS | The same static build runs on nginx and CloudFront. The font ships inside the build |
| **VI. Secure by Default** | PASS | No secrets or configuration added. No third-party origin, so the CSP needs no change. Text is rendered as text, never as HTML |
| **VII. Observable Services** | PASS | Unchanged |
| **Platform constraints** | PASS | Svelte 5 runes only, now lint-enforced. The app stays a static build. Reusable UI and the tokens live in the Stencil library, which the constitution requires |
| **Quality gates** | PASS (planned) | Unit tests for the ribbon mapping, `AsyncArea` and `DayLogger`. Contract tests: unchanged and still passing. Authorization: the existing manager-page and guard tests are kept. Compose end to end: `smoke all` unchanged. Docs: README walkthrough and screenshots |

**Re-check after Phase 1:** PASS. The design adds no service, store, API or language. One decision
is recorded: **D35** in the system design's decision log (components and rendering mode), and
section 8's Components line is updated. The spec is consistent; the plan pins one detail the spec
leaves open: the ribbon's selected day defaults to today, so "Done" is visible without a first
click (R3).

## Project Structure

### Documentation (this feature)

```text
specs/009-ui-makeover-standards/
├── plan.md, research.md, data-model.md, quickstart.md
├── contracts/   README.md, design-tokens.md, ui-components.md, app-structure.md,
│                frontend-conventions.md
└── tasks.md     (/speckit-tasks)
```

### Source Code (repository root)

```text
frontend/
├── eslint.base.js                 shared lint rules (R7)
├── .prettierrc.json
├── ui-components/src/
│   ├── tokens/                    tokens.css, foundation.css, contrast.test.ts
│   ├── utils/                     dates.ts, keyboard.ts, constants.ts, types.ts
│   └── components/tp-<name>/      tsx, css, types.ts, constants.ts, messages.ts, spec
└── web/src/
    ├── lib/                       core, api, session, navigation, messages, habits, streaks,
    │                              challenges, analytics, admin, pages
    ├── routes/                    unchanged paths; pages compose only
    └── tests/                     setup registers the library; one axe check per page
docs/
├── architecture/system-design.md  D35, section 8
└── walkthrough/screenshots/       README.md checklist and images
CLAUDE.md                          "Svelte and Stencil conventions", commands
```

**Structure Decision**: the existing two frontend workspaces, reorganized as in
[contracts/app-structure.md](contracts/app-structure.md). Nothing outside `frontend/`, `docs/` and
CLAUDE.md changes.

## Delivery order

1. **Spike** (R2): render a scoped component inside a page test. This picks the test strategy
   before anything else depends on it.
2. **Tooling**: lint and Prettier configs, with the rules on but scoped to new folders, so work
   lands green.
3. **Tokens and foundation**, then the contrast test.
4. **Library**: the new components, then restyling the eight existing ones.
5. **App core**: `core/`, the `api/` split, `messages/`, `AsyncArea`, `DayLogger`, ribbon mapping.
6. **Pages**, by user story: dashboard and habits (User Story 1), then challenges, analytics and the
   manager view, then admin, sign-in and register (User Story 2).
7. **Lint over everything**, conventions in CLAUDE.md, D35, screenshots.

## Complexity Tracking

| Choice | Why needed | Simpler alternative rejected because |
| --- | --- | --- |
| Scoped (light DOM) rendering for the new components, `experimentalSlotFixes` | Autofill, label and IDREF association, and role-based tests all need native controls in the document tree (R2) | Shadow DOM breaks FR-018 and cross-root ARIA; CSS classes alone don't meet FR-014 |
| A state class per page | Areas load and fail independently, and pages must stay at most 150 lines | `+page.ts` load blocks the page on its slowest area, and duplicates the session and 401 handling |
