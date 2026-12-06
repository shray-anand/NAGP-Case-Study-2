# Svelte and Stencil conventions

The section FR-019 adds to CLAUDE.md, beside "C# conventions" and "CDK conventions". It applies to
`frontend/web` and `frontend/ui-components`. Test files and tooling files (`vite.config.ts`, `stencil.config.ts`, the ESLint configs, `scripts/`) are exempt from the length limits only;
generated files (`src/lib/api/generated/`, `components.d.ts`) are exempt from everything. Every
automatic rule is an error (clarification 4).

| # | Rule | Enforced by |
| --- | --- | --- |
| 1 | A route page only composes components and holds page-specific layout: at most 150 lines | `max-lines` |
| 2 | Every other source file has one responsibility and at most 200 lines | `max-lines`; review |
| 3 | Types, interfaces and enums live only in `types.ts` files (hand-written `.d.ts` declaration files, such as `svelte-elements.d.ts` and `app.d.ts`, are exempt) | `no-restricted-syntax` |
| 4 | Named constants (`SCREAMING_CASE`) live only in `constants.ts`; user-facing text only in `messages/` (app) or a component's `messages.ts` (library) | `no-restricted-syntax`; review |
| 5 | No literal text in markup or in `aria-label`, `placeholder`, `title`, `alt`, `label` or `heading` attributes | `no-restricted-syntax` (`SvelteText`, `JSXText`, attribute selectors) |
| 6 | No magic numbers outside `constants.ts` (except -1, 0, 1, 2) | `@typescript-eslint/no-magic-numbers` |
| 7 | Colours, sizes, spacing, radii, shadows, durations, easings and z-index come from tokens (literals allowed in `tokens.css` and `@media` conditions), in stylesheets, inline `style` attributes and the library's SVG attributes alike; no `text-transform: uppercase` and no gradients (FR-005) | `token-usage.test.ts`, extended to the library |
| 8 | API paths, limits, polling intervals, role and status names are named constants | review (`api/constants.ts`, feature `constants.ts`) |
| 9 | Fetching, polling and watching live in `lib/` modules or state classes, never in a `.svelte` file | `no-restricted-syntax` (`fetch`, `setTimeout`, `setInterval` in `.svelte`) |
| 10 | Errors become text only through `toMessage(error)`; loading state only through `AsyncArea` / `AreaState` | review; a test greps for `GENERIC_ERROR` outside `core/` and `api/http.ts`, which builds the problems |
| 11 | Reusable UI is a library component; the app keeps only route-specific components | review |
| 12 | Page `<style>` holds only page-specific layout; shared layout is in `foundation.css` | review |
| 13 | Every module starts with a one- or two-line comment saying what it is for; exported members have explicit types | `file-headers.test.ts`; `@typescript-eslint/explicit-module-boundary-types` |
| 14 | Svelte 5 runes only: no `export let`, `$:` or `svelte/store` | `no-restricted-syntax`, `no-restricted-imports` |
| 15 | Library components: new ones `scoped`, existing ones `shadow`; every string is a property with a default in `messages.ts` | review; spec tests |
| 16 | Formatting | `prettier --check` (`printWidth` 120, single quotes) |

`npm run lint` runs `eslint` and `prettier --check` in both workspaces, then the existing
`svelte-check` and `tsc`.
