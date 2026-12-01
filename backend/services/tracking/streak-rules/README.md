# Streak rules

The one definition of a TeamPulse streak (spec FR-012 to FR-015,
`specs/004-event-pipeline-streaks/data-model.md` section 4). Two implementations follow it:
- **`streak-processor`** (TypeScript, `backend/lambdas/streak-processor/src/streak-rules.ts`)
  computes the processor values from a habit's day statuses.
- **Event Tracking's read side** (C#, `Domain/Streaks/StreakSnapshot.CurrentOn`) applies the lapse
  rule for the member's calendar day.

Both are tested against every case in [cases.json](cases.json). To change a rule, change this file
and the cases first, then both implementations.

## Inputs

- **Day statuses:** at most one per calendar day (`YYYY-MM-DD`) of one habit, each `done` or
  `missed`. A day with no status is "unlogged".
- **`today`** (reads only): the member's calendar day, sent by the app.

Dates are calendar dates. Consecutive means one calendar day apart, with no time zone involved.

## Processor values

| Value | Rule |
|---|---|
| Run | A maximal sequence of consecutive calendar days whose statuses are all `done`. A `missed` day or an unlogged day ends it |
| `latestDoneDate` | The latest day whose status is `done`. None when no day is `done` |
| `longestStreak` | The length of the longest run, or 0 |
| `currentStreak` | 0 when there is no `done` day, or when any day after `latestDoneDate` has status `missed` (the member broke the streak). Otherwise the length of the run that ends on `latestDoneDate` |

`currentStreak` is not adjusted for time passing. A run whose latest done day is weeks old still has
its length here. That is the value `StreakUpdated` publishes.

**Changed:** the pair `(currentStreak, longestStreak)` after a change differs from the stored pair,
or from `(0, 0)` when there was none. Only a changed pair publishes `StreakUpdated`.

## Read values (lapse)

| Value | Rule |
|---|---|
| Current streak | `currentStreak` when `latestDoneDate` is on or after `today − 1`, otherwise 0 |
| Longest streak | `longestStreak` |

So a run that ends yesterday still counts before the member logs today, and a missed day logged
today ends it at once (through the processor's `currentStreak`).

## Changes that arrive out of order

The processor keeps one status per day, with the time of the change that set it (`changedAt`, the
envelope's `occurredAt`) and that change's `eventId`. An incoming change for the same day replaces
it only when its `occurredAt` is later, or equal with a greater `eventId` (ordinal string
comparison). Otherwise it is stale and changes nothing. That is a total order, so every delivery
order ends at the same statuses, and so at the same streak.

## Case format

`cases.json` is an array of objects:

```json
{
  "name": "three done days ending today",
  "entries": [{ "date": "2026-11-28", "status": "done" }],
  "today": "2026-11-30",
  "expected": {
    "processor": { "currentStreak": 3, "longestStreak": 3, "latestDoneDate": "2026-11-30" },
    "read": { "currentStreak": 3, "longestStreak": 3 }
  }
}
```

- `entries` are the final day statuses, in any order, with at most one per date.
- `expected.processor` is what `computeStreak(entries)` returns.
- `expected.read` is what `CurrentOn(today)` returns from `expected.processor`.
