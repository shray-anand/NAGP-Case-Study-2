# Analytics rules

The rules behind a member's own analytics and their team's aggregates, written once
(specs/006-insights-manager-view data-model.md sections 1, 3, 6, 7 and 9, research R4 to R7). Two
sides follow them, and both test against [`cases.json`](cases.json):

- **Writing side**, `backend/lambdas/analytics-aggregator/src/projection.ts`: run maintenance and
  member-day deltas (`test/projection.test.ts`).
- **Reading side**, the Insight service: the streak trend read-off, completion rates and the team
  aggregate policy (`Insight.Tests/Unit/StreakTrendTests.cs`, `CompletionRateTests.cs`,
  `TeamAggregatePolicyTests.cs`).

Dates are calendar dates, `YYYY-MM-DD`. A habit's status on a day is `done`, `missed` or unlogged.

## Runs

A **run** is a maximal interval of consecutive days on which one habit is `done`, as slice 5's
streak rules define it: a `missed` or unlogged day ends it.

`HabitRuns.runs` keeps a habit's done days as sorted, non-overlapping, non-adjacent intervals
`"<start>/<end>"`, both ends inclusive. The list is the habit's done-day set, nothing else.

**`setDay(runs, date, done)`:**
- **`done = true`:** insert `date/date`, then merge it with an interval ending the day before or
  starting the day after. A day already inside an interval changes nothing.
- **`done = false`:** remove the day from its interval. That shrinks it (the day was an end),
  splits it in two (the day was inside) or removes it (it was the only day). A day in no interval
  changes nothing.

*Example:* `["03-08/03-09", "03-11/03-12"]`, set `03-10` done → `["03-08/03-12"]`. Set `03-10`
missed again → `["03-08/03-09", "03-11/03-12"]`.

**Pruning:** on every write, intervals ending more than 400 days before the write's UTC date are
dropped (research R10). Analytics go back at most 365 days, so no visible day is ever affected.

## Member-day deltas

A member's day figures (`MemberDay.done`, `MemberDay.missed`, per date and activity type) change only
by `ADD`. With `old` the status the aggregator has stored for the habit and day (or none) and `new`
the incoming status:

```
dd = [new = done]   − [old = done]
dm = [new = missed] − [old = missed]
```

Each is −1, 0 or 1. The stored status, not the event's `previousStatus`, is the `old`: the
aggregator may see changes in another order than Tracking made them. A change only applies when it
is newer than the stored one: a later `occurredAt`, or the same `occurredAt` and a greater `eventId`
(ordinal). An older change is **stale** and changes nothing.

*Example:* stored `done`, incoming `missed` → `dd = −1`, `dm = +1`. Stored `done`, incoming newer
`done` → `0`, `0`: the status item is rewritten (its `changedAt` moves on) and the counts stay.

`MemberDay.completed` counts habits of the type completed that day (`HabitCompleted`, on the UTC
date of the envelope's `occurredAt`), once per habit.

## Streak trend

| Term | Definition |
|---|---|
| `streakOn(habit, d)` | `d − start + 1` for the run of the habit that contains `d`; 0 when `d` is in no run |
| Streak trend (type `T`, day `d`) | `max streakOn(h, d)` over the member's habits of type `T`; 0 when there are none |
| Longest run in range | The highest streak trend value of the type over the range |
| Best streak (type `T`) | `max(max longestStreak over the type's habits, longest run in range)` |

A run that starts before the range counts its earlier days: `streakOn` is the run's length up to
`d`, wherever it started. A habit whose activity type isn't known yet (only a `StreakUpdated` has
arrived) is left out until it has one.

*Example:* runs `["03-01/03-06"]`, range `03-04` to `03-08` → trend `4, 5, 6, 0, 0`; longest run in
range `6`. With a stored `longestStreak` of `9`, the best streak is `9`.

## Completion rate

`null` when `done + missed = 0`. Otherwise the percentage rounded to the nearest whole number,
halves up, in integers:

```
total = done + missed
rate  = floor((200 × done + total) / (2 × total))
```

Every figure, daily or combined, computes its rate from its own counts, never as an average of
rounded rates. *Example:* 1 of 8 → `floor(208 / 16) = 13` (12.5 rounds up).

## Team aggregate policy

A **bucket** is one team, one day and one activity type: the sums of the team's member days, and the
set of members with at least one entry of that type that day.

| Rule | Definition |
|---|---|
| Minimum group size | 3 |
| Bucket | **Shown** when it has at least 3 contributors. Otherwise **withheld**. A bucket with no data is withheld too |
| Shown figure | `withheld: false`, `contributors`, `done`, `missed`, `completionRate` |
| Withheld figure | `withheld: true`; `contributors`, `done`, `missed` and `completionRate` are all `null` |
| Combined figure over buckets `S` | Built from the shown buckets of `S` only: `done` and `missed` are their sums, `contributors` the size of the union of their contributor sets. Withheld when no bucket of `S` is shown |
| A day | Combined over the selected types' buckets of that day |
| A type's day | The bucket itself |
| A type's total | Combined over the type's buckets in the range |
| The total | Combined over every selected bucket in the range |

Every number a reader sees is therefore a sum of buckets they can also see: subtracting one figure
from another can't recover a withheld bucket (D25).

*Example (quickstart section 3):* exercise on a day with 3 contributors (3 done) is shown; sleep with
1 contributor (1 missed) is withheld; the day across all types shows the exercise figure alone,
`3 contributors, 3 done, 0 missed, 100%`.

## `cases.json`

`{ "members": [...], "rates": [...], "policy": [...] }`.

**Member case:** `name`, `habits` (`[{ habitId, activityType }]`), `changes` (`[{ habitId, date,
status }]`, applied in order, each newer than the one before), optional `completions`
(`[{ habitId, date }]`), optional `longestStreaks` (`{ habitId: n }`, the latest `StreakUpdated`),
`range` (`from`, `to`), and `expected`:
- `runs`: per habit, the intervals after every change;
- `days`: `[{ date, activityType, done, missed, completed? }]`, every member day that isn't all
  zeros, over all dates (not only the range); `completed` is 0 when absent;
- `trend`: `[{ activityType, date, streak }]`, the trend's non-zero values inside the range;
- `longestRunInRange` and `bestStreak`: per activity type that has habits.

**Rate case:** `done`, `missed`, `expected` (an integer or `null`).

**Policy case:** `name`, `buckets` (`[{ date, activityType, contributors: [ids], done, missed }]`),
`range`, optional `activityType`, and `expected` in the response's shape:
- `total`: a figure;
- `days`: one `{ date, ...figure }` per date of the range;
- `activityTypes`: `{ type: { total, days } }`. With an `activityType` filter it holds exactly that
  type. Without one, the response lists all five types, and a type missing from `expected` is
  entirely withheld.

A figure is written `{ "withheld": true }` or `{ "contributors": n, "done": n, "missed": n,
"completionRate": n }`.
