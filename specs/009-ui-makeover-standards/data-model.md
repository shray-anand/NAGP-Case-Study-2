# Data model: slice 10

No stored data changes. These are the frontend's own shapes: each lives in a `types.ts` file
(FR-021).

## 1. RibbonDay (`ui-components/src/components/tp-week-ribbon/types.ts`)

| Field | Type | Rule |
| --- | --- | --- |
| `date` | `string` | `YYYY-MM-DD`, the member's local day |
| `status` | `'done' \| 'missed' \| 'unlogged'` | from the stored entry; none = `unlogged` |
| `selectable` | `boolean` | exactly when today's app offers Done/Missed for that day: inside the 7-day logging window, not before the day before the habit's creation, habit active (FR-011, slice 4 FR-015) |
| `band` | `'none' \| 'start' \| 'middle' \| 'end'` | position in a run of 2+ consecutive `done` days inside the 7 days; a single done day is `none`. Days before the window are not read: a run that started earlier is cut at the window's first day, which is `start` if the next day is done and `none` otherwise |
| `isToday` | `boolean` | the last day |

Built by `habits/ribbon.ts` from the habit and its entries for `[today − 6, today]`. Pure and
unit-tested, including a run that started before the window and a habit created yesterday.

## 2. AreaState and AsyncArea (`web/src/lib/core/types.ts`, `area.svelte.ts`)

`AreaState = 'loading' | 'unavailable' | 'empty' | 'ready'`. It replaces the 7 local types, and
`analytics.ts`'s `LoadState`: `forbidden` becomes `unavailable` with the forbidden message, so
the visible behaviour is unchanged.

`AsyncArea<T>`: `state`, `value: T | null`, `message: string | null`, and
`run(load: () => Promise<T>, isEmpty?: (value: T) => boolean, describe?: (error: unknown) => string)`.
`describe` defaults to `toMessage`; analytics passes its own to show the forbidden text. `Area<T>`
in `area.svelte.ts` implements it and adds `replace(value)`, for a value an action changed. Only the
latest run's result is kept. `ApiProblem` lives beside `toMessage` in `core/errors.ts`, so every
error-to-text rule is in one module (FR-024).

```text
loading ──ok, isEmpty──▶ empty
loading ──ok──────────▶ ready
loading ──error───────▶ unavailable   (message = toMessage(error); a 401 has already redirected)
any ──run()───────────▶ loading       (retry or filter change; value kept until replaced)
```

## 3. DayLogger (`web/src/lib/habits/day-logger.svelte.ts`)

One per habit on a page: `pendingDay`, `message`, `canRetry`, `lastAttempt`. It is given two
callbacks by the page's state class: `onLogged(entry)` and `reload(detail)`. It starts no watch
itself: the state class's `onLogged` does that, exactly where today's page does (the dashboard
watches the streak and challenge progress, the habit page the streak, the habit list nothing).

| Outcome of `log(day, status)` | Result |
| --- | --- |
| 2xx | entry replaces the day; `onLogged(entry)` is called once |
| 503 / unreachable | status unchanged; `message` = not saved, `canRetry` = true |
| 409 | `message` = the problem's detail; `reload(detail)` reloads the habit |
| other | `message` = `toMessage(error)` |

## 4. Message (`web/src/lib/messages/*.ts`, `components/*/messages.ts`)

A frozen object per feature: keys in camelCase, values in sentence case. A value that needs data is
a function, for example `streakDays(n)`. Today's exact wording is kept wherever a test asserts it,
and changed only where FR-007 requires.

## 5. DesignToken

Name, value and one role (text, graphic, background, decorative, status), listed in
[contracts/design-tokens.md](contracts/design-tokens.md).
