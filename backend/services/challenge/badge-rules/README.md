# Badge rules

The badge catalog and its rules (specs/005-challenges-leaderboards-badges data-model.md sections 8
and 11, research R8, FR-022 and FR-023), written once:
- [`badges.json`](badges.json): the catalog. Each badge has an `id` (a slug, the only badge value
  events and the progress store carry), a `name`, a `description` of what it asks for, and a `rule`.
  The file's order is the display order.
- [`cases.json`](cases.json): sequences of events for one member with the badges each step awards.

`challenge-processor` imports `badges.json` and evaluates every rule
(`backend/lambdas/challenge-processor/src/badges.ts`), tested against `cases.json`. The Challenge
service embeds the same file and serves `id`, `name` and `description` in `getMyBadges`. Adding a
badge of an existing kind is a data change; a new kind needs code in the processor first.

## Rule kinds

| `rule.kind` | Holds when | Evaluated on |
|---|---|---|
| `firstDoneDay` | the event logs a day as `done` | `ActivityLogged` with status `done`, even one older than the stored status for its day: the member did mark a habit as done |
| `longestStreakAtLeast` (with `days`) | the event's `longestStreak >= days`: the threshold is reached or passed, so a jump from 5 to 9 earns the 7-day badge | `StreakUpdated` |
| `habitCompleted` | always | `HabitCompleted` |
| `challengeTargetReached` | a change makes one of the member's challenge progress items reach its target (`countedDays` goes from below the target to at least the target) | `ActivityLogged` and `ChallengeJoined` (a join whose already-counted days reach the target) |

These four kinds are the complete list. The Challenge service's catalog test checks that every
`rule.kind` in `badges.json` is one of them.

## Awarding

- **At most once per member per badge:** a badge is awarded when its rule holds and the member
  doesn't hold it yet. The award is written with a condition that it doesn't exist, so two events
  awarding the same badge at once award it once.
- **Never withdrawn:** a later correction that undoes the trigger (a done day changed to missed, a
  shorter streak) keeps the badge.
- **`awardedOn`** (`BadgeAward.awardedOn`, `YYYY-MM-DD`):
  - `firstDoneDay`: the logged day's `activityDate`;
  - `challengeTargetReached`: the progress item's `reachedTargetOn`, the `target`-th counted day in
    date order when the target was first reached (scoring-rules README);
  - otherwise: the UTC date of the event's `occurredAt`.
- Each award publishes one `BadgeAwarded` with `userId` and `badgeId` only.

## Case format (`cases.json`)

`{ "cases": [...] }`. Each case has a `name` and `steps`. A step is one event for the member:
- `{ "event": "ActivityLogged", "status": "done" | "missed" }`
- `{ "event": "StreakUpdated", "longestStreak": n }`
- `{ "event": "HabitCompleted" }`
- `{ "event": "TargetReached" }`: a challenge progress item reached its target

and `expectedAwards`, the badge ids that step newly awards, in catalog order.
