# Challenge scoring rules

The rules that turn a member's logged days into challenge progress and their team's standing
(specs/005-challenges-leaderboards-badges data-model.md sections 5 to 7 and 10, research R7, FR-008
and FR-009). They are written once, here. `challenge-processor` implements them in
`backend/lambdas/challenge-processor/src/scoring.ts` and is tested against every case in
[`cases.json`](cases.json). The Challenge service never counts: it reads the stored results.

All dates are calendar days, `YYYY-MM-DD`, with no time zone and no clock.

## Day statuses

The processor keeps each habit's status on each day, for every member, joined or not
(clarification Q2). A change replaces the stored status only when it is newer: a later `occurredAt`,
or the same `occurredAt` and a greater `eventId`. An older change is stale and changes nothing.

A member's day `D` is **done** for activity type `T` when at least one of their habits of type `T`
has status `done` on `D`, as the statuses currently stand. Two habits done on one day make one done
day. A correction of one of them to `missed` leaves the day done while the other is still done.

## Member progress

- **Counting window:** from `max(joinedOn, startDate)` to `endDate`, both inclusive. `joinedOn` is
  the member's own calendar day when they joined.
- **Counted day:** a date in the counting window that is a done day for the challenge's activity
  type. A done day on `joinedOn` counts even if it was logged before the join. Days before the
  window, after `endDate`, and of other activity types never count. A day inside the window logged
  late, after the challenge ended, still counts.
- `countedDays` = the number of counted days. It may exceed the target.
- `percentComplete` = `floor(100 × min(countedDays, target) / target)`, from 0 to 100.
- `reachedTargetOn`: when `countedDays` first reaches the target, the `target`-th counted day in date
  order at that moment. Set once and never cleared (the finisher badge's date, badge-rules README).

## Team standing

One per team with at least one participant in a challenge.

- `participants`: goes up by 1 per processed join, never down (members can't leave).
- `score` = `Σ countedDays` over the team's participants: the team's total counted days.
- `cappedDays` = `Σ min(countedDays, target)`.
- `percentComplete` = `floor(100 × cappedDays / (participants × target))`, from 0 to 100. Every
  participant counts equally, and overshooting the target adds to `score` but not to the percentage.

**Updating a standing** from one member's old and new `countedDays` (`o`, `n`):
`score += n − o`, `cappedDays += min(n, target) − min(o, target)`, then recompute
`percentComplete`. A join adds 1 to `participants`, with `o = 0` and `n` the member's initial count.
A change publishes `ChallengeProgressUpdated` when `score`, `participants` or `percentComplete`
changed.

## Case format (`cases.json`)

`{ "members": [...], "teams": [...] }`

- **Member case:** `name`, `enrollment` (`joinedOn`, `startDate`, `endDate`, `target`,
  `activityType`), `days` and `expected` (`countedDates` in date order, `countedDays`,
  `percentComplete`). `days` is a list of `{ date, habitId, activityType, status }` applied in
  order: a later entry for the same habit and date replaces an earlier one, as a newer change does.
- **Team case:** `name`, `target`, `members` (each participant's `countedDays`) and `expected`
  (`participants`, `score`, `cappedDays`, `percentComplete`).
