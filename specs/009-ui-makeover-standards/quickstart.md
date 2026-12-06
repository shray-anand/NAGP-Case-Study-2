# Quickstart: validating slice 10

Prerequisites as in CLAUDE.md: Node 26.13.1, `npm ci` at the root, Docker for the Compose check.

## 1. Build, lint, test

```sh
npm run build -w @teampulse/ui-components && npm run build -w @teampulse/web
npm run lint -w @teampulse/ui-components && npm run lint -w @teampulse/web
npm test -w @teampulse/ui-components && npm test -w @teampulse/web
```

Expected: all pass. `lint` now runs ESLint and Prettier as errors (SC-004). The page tests include
one axe-core check each (SC-002).

## 2. The rules bite (User Story 3)

In a scratch copy of any route page, add a literal colour, an inline `interface`, a `const MAX = 5`,
raw text such as `<p>Hello</p>` and enough lines to exceed 150. Expect `npm run lint -w
@teampulse/web` to report each one. Revert.

## 3. Behaviour checks did not go down (SC-006)

Count only the test files that existed at `35baa21`, followed through renames, so the tests this
slice adds can't hide a lost check:

```bash
git add -A frontend   # staged, so moved files count as renames, not additions
added=$(git diff --cached -M --name-only --diff-filter=A 35baa21 -- frontend)
files=$(git ls-files frontend/web/src frontend/ui-components/src | grep -E '\.(test\.ts|spec\.tsx)$' \
  | grep -vxF -f <(printf '%s\n' $added))
grep -hoE "^\s*(it|test)\(" $files | wc -l   # baseline 369
grep -ho "expect(" $files | wc -l             # baseline 1030
```

Both counts must be at least the baseline (R11). Add back any check R2 lists as moved into a new
library spec.

## 4. Nothing hard-coded or duplicated (SC-005)

```sh
grep -rn "GENERIC_ERROR" frontend/web/src --include=*.ts --include=*.svelte | grep -v "lib/core/" | grep -v "lib/api/http.ts" | grep -v "/tests/"   # nothing
grep -rnE "'loading' \| 'ready'" frontend/web/src | grep -v "lib/core/types.ts"                     # nothing
```

## 5. In the browser (User Stories 1 and 2)

`docker compose up -d --wait --build`, then http://localhost:8080:
1. Register, create three habits, and log today for each from the dashboard's ribbons in under 20 s
   (SC-001). Log two earlier days for one habit: the band joins them.
2. Stop Event Tracking (`docker compose stop tracking`) and log a day: the status stays and a retry
   is offered. Start it again and retry.
3. Keyboard only: Tab to a ribbon, arrow across days, Enter on Done.
4. Turn on reduced motion in the OS: logging shows no animation.
5. At 360 px and at 200% zoom, visit every page in FR-008 as a member, a manager and the
   administrator: no horizontal scroll (SC-003); the manager's withheld figures still read as
   withheld.
6. In the network panel, every request goes to the app's own origin, and the font file is under
   100 KB (SC-007).
7. Sign out, then sign in with the browser's saved password: autofill fills both fields (FR-018).

## 6. Unchanged system

`docker compose run --rm smoke all` passes unchanged (FR-027). `git diff 35baa21 --stat -- backend
contracts infra` (the slice 9 commit this branch starts from) shows nothing.

## 7. Screenshots

Every page in `docs/walkthrough/screenshots/README.md` has a current image (SC-008).
