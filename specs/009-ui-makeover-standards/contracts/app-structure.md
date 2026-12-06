# App and library structure

## App: `frontend/web/src/`

```text
lib/
├── core/              errors.ts (ApiProblem, toMessage), area.svelte.ts (Area, an AsyncArea), dates.ts, return-to.ts,
│                      constants.ts, types.ts (AreaState)
├── api/               http.ts (request), constants.ts (paths), types.ts (schema aliases),
│                      identity.ts, habit.ts, tracking.ts, challenge.ts, insight.ts
├── session/           session.svelte.ts, claims.ts, constants.ts, types.ts
├── navigation/        links.ts, constants.ts, types.ts
├── messages/          common.ts, auth.ts, habits.ts, challenges.ts, analytics.ts, admin.ts
├── habits/            ribbon.ts (entries → RibbonDay[]), day-logger.svelte.ts, filters.ts,
│                      constants.ts, types.ts, components/
├── streaks/           load.ts, watch.ts, constants.ts, types.ts
├── challenges/        leaderboard.ts, watch.ts, filters.ts, constants.ts, types.ts, components/
├── analytics/         series.ts, filters.ts, constants.ts, types.ts, components/
├── admin/             constants.ts, types.ts, components/
└── pages/             one <page>-state.svelte.ts per route (table below)
routes/                +page.svelte files that compose only (≤150 lines)
tests/                 unchanged location; setup registers the library (R2)
```

- `api/client.ts` (334 lines) splits by service; `url-filters.ts` (258) splits into each feature's
  `filters.ts`; `session.svelte.ts` (209) splits its claim decoding into `claims.ts`.
- `DayLogControls`, `ErrorSummary`, `FormField` and the per-page section and empty markup are
  replaced by library components. `AnalyticsFilterControls` and `TeamFigureSummary` stay as
  route-specific components in `analytics/components/`.
- Imports keep the `#lib/*` subpath with explicit extensions.

## Page state classes

Each class takes its inputs in the constructor, exposes `AsyncArea` fields and actions, and has
`dispose()`. Pages call nothing else.

| Route | Class | Areas and actions |
| --- | --- | --- |
| `/` | `DashboardState` | account, today (habits, entries), streaks, challenges; `log(habitId, day, status)` |
| `/habits` | `HabitListState` | habits, streaks, entries for the ribbon week; filters; `log` |
| `/habits/new` | `NewHabitForm` | fields, field errors, `submit()` |
| `/habits/[habitId]` | `HabitDetailState` | habit, week, history, streak; `log`, `archive`, `complete` |
| `/habits/team` | `TeamHabitsState` | team habits; filters |
| `/habits/history` | `HistoryState` | entries; filters |
| `/challenges` | `ChallengeListState` | challenges; filters; `join` |
| `/challenges/[challengeId]` | `ChallengeDetailState` | challenge, progress, leaderboard; `join` |
| `/challenges/badges` | `BadgesState` | badges |
| `/analytics` | `AnalyticsState` | own figures, team figures; filters |
| `/manager` | `TeamViewState` | teams (admin picker), team figures; filters |
| `/admin/users`, `/admin/teams`, `/admin/challenges` | `AdminUsersState`, `AdminTeamsState`, `AdminChallengesState` | lists; their create, change and delete actions with confirmation |
| `/signin`, `/register` | `SignInForm`, `RegisterForm` | fields, errors, `submit()` |

`DayLogger` (in `habits/`) holds one habit's pending day, message and retry, and is shared by the
three pages with ribbons; it keeps today's rules (no optimistic update, 503 retry, 409 reload). The
state class passes it `onLogged` and `reload` callbacks and starts any watch itself: `DashboardState`
the streak and progress watches, `HabitDetailState` the streak watch, `HabitListState` none.

## Library: `frontend/ui-components/src/`

```text
tokens/        tokens.css, foundation.css, contrast.test.ts
fonts/         (copied at build from @fontsource-variable/schibsted-grotesk)
utils/         dates.ts, keyboard.ts (roving tabindex), constants.ts, types.ts
components/tp-<name>/
               tp-<name>.tsx, tp-<name>.css, types.ts, constants.ts, messages.ts, tp-<name>.spec.tsx
```

`tp-trend-chart.tsx` (466 lines) splits into the component, `scales.ts`, `paths.ts` and
`legend.tsx` helpers inside its folder.
