# Data Model: Insights and the Manager View

This slice adds the Insight service's two high-throughput tables, the analytics rules, the team
aggregate policy and access rule, two read models, three routing rules, and the settings the service
and `analytics-aggregator` need. Tasks cite fields as `<Entity>.<field>`, using the entity names in
the section headings.

The HTTP shapes are defined in [`contracts/openapi/insight.yaml`](../../contracts/openapi/insight.yaml).
The consumed event payloads are unchanged ([`contracts/events/`](../../contracts/events/)). The
envelope, the error format and the log entry format are those of slices 2 and 4. The
processed-event record is slice 5's, with slice 6's empty-result rule. This document states only
what is new.

Sections 1 to 4 live in **`insight-user-daily`** and section 5 in **`insight-team-daily`** (research
R3). Both tables have keys `pk` and `sk` (strings) and TTL attribute `expiresAt`, and both are owned
by the Insight service. Only `analytics-aggregator` writes them. The service only reads them. No
other service or Lambda touches either (Principle II, FR-018).

Dates are calendar dates, `YYYY-MM-DD`. IDs are lower-case UUIDs as they appear in events.

## 1. Habit runs (`HabitRuns`, `pk = USER#<userId>`, `sk = RUNS#<habitId>`)

One per habit the aggregator has seen. It is the guard for every change to the habit (research R4),
and the projection the streak trend is read from (R5).

| Attribute | Type | Rule |
|---|---|---|
| `pk`, `sk` | S | As above |
| `habitId` | S | As in the key |
| `activityType` | S or absent | From the first `ActivityLogged` or `HabitCompleted` for the habit. Absent when only a `StreakUpdated` has arrived. Never changes (slice 4) |
| `runs` | L of S | The habit's done days as sorted, non-overlapping, non-adjacent intervals `"<start>/<end>"` (both inclusive). May be empty. Intervals ending more than 400 days before the write are dropped (R10) |
| `longestStreak` | N or absent | From the newest `StreakUpdated` applied |
| `streakChangedAt`, `streakEventId` | S or absent | That update's envelope `occurredAt` and `eventId`, for the newer-than rule |
| `completedOn` | S or absent | The UTC date of the `HabitCompleted` envelope's `occurredAt`. Set once |
| `version` | N | Starts at 1, goes up by 1 on every write. Every write is conditioned on the value read, or on `attribute_not_exists(pk)` for the first |
| `updatedAt` | S | ISO 8601 UTC |
| `expiresAt` | N | Epoch seconds of the write's time + 400 days |

**Run maintenance (`setDay(runs, date, done)`):** setting a day to done inserts `date/date` and
merges it with an interval ending the day before or starting the day after. Setting it to not done
removes the day from its interval, which shrinks it, splits it in two, or removes it. Defined once in
`analytics-rules` (section 6).

## 2. Habit day status (`HabitDayStatus`, `sk = STATUS#<habitId>#<date>`)

The aggregator's copy of one habit's status on one day.

| Attribute | Type | Rule |
|---|---|---|
| `pk` | S | `USER#<userId>` |
| `sk` | S | `STATUS#<habitId>#<activityDate>` |
| `status` | S | `done` or `missed` |
| `changedAt` | S | ISO 8601 UTC, the envelope's `occurredAt` of the change that set it |
| `eventId` | S | That change's envelope `eventId`, the tie-breaker |
| `expiresAt` | N | Epoch seconds of `activityDate` + 400 days, 00:00 UTC |

**Replacement rule:** slice 5's. An incoming change applies only when `occurredAt > changedAt`, or
equal with a greater `eventId` (ordinal). Otherwise it is **stale** and writes nothing. A newer
change with the same status still rewrites the item (`changedAt`, `eventId`) with zero deltas.

## 3. Member day (`MemberDay`, `sk = DAY#<date>#<activityType>`)

One member's figures for one day and one activity type: the source of every own-analytics count
(FR-002, FR-003, FR-005). Readable only by that member.

| Attribute | Type | Rule |
|---|---|---|
| `pk` | S | `USER#<userId>` |
| `sk` | S | `DAY#<date>#<activityType>`, so a range is one `BETWEEN DAY#<from> AND DAY#<to>#~` Query |
| `date`, `activityType` | S | As in the key |
| `done`, `missed` | N | Entries of that type on that day with that status. Changed only by `ADD` with the deltas of section 7's processing table. Never negative |
| `completed` | N | Habits of that type completed on that day (`HabitCompleted`). `ADD 1` once per habit |
| `expiresAt` | N | Epoch seconds of `date` + 400 days |

An absent attribute reads as 0. An absent item means no entries and no completions.

## 4. Processed-event record (`ProcessedEvent`, `pk = PROCESSED#analytics-aggregator#<eventId>`)

Slice 5's record, written by the shared module in `insight-user-daily`, the consumer's own table.
Slice 6's rule holds: an empty result (`stale`, `unchanged`) writes no record. The aggregator
publishes nothing, so `outgoing` is always empty and no record is ever marked sent.

## 5. Team bucket (`TeamBucket`, table `insight-team-daily`, `pk = TEAM#<teamId>`, `sk = DAY#<date>#<activityType>`)

One team's figures for one day and one activity type (FR-008). The only place figures built from
several members' days are kept.

| Attribute | Type | Rule |
|---|---|---|
| `pk`, `sk` | S | As above. The day is the member's `activityDate` |
| `teamId`, `date`, `activityType` | S | As in the key |
| `done`, `missed` | N | Sum over the team's members of their `MemberDay` counts for the same day and type. Changed by `ADD` in the same transaction as the members' counts |
| `contributors` | SS | Member IDs with at least one entry of that type on that day. Changed only by `ADD`: entries are never deleted (slice 4), so a contributor stays one. **Never returned by any operation** (research R7) |
| `expiresAt` | N | Epoch seconds of `date` + 400 days |

A bucket is created by the first `ActivityLogged` for its key, so `contributors` is never empty.
`HabitCompleted` doesn't touch team buckets (spec Assumptions).

## 6. Analytics rules (`AnalyticsRules`)

Defined once in `backend/services/insight/analytics-rules/README.md`, with
`backend/services/insight/analytics-rules/cases.json` (research R5). The aggregator implements the
writing side (`analytics-aggregator/src/projection.ts`): run maintenance and day deltas. The service
implements the reading side: the trend read-off, completion rates and the policy (section 7).

| Term | Definition |
|---|---|
| Run | A maximal interval of consecutive days on which one habit is `done` (slice 5's streak rules) |
| `streakOn(habit, d)` | `d − start + 1` for the run containing `d`, else 0 |
| Streak trend (type `T`, day `d`) | `max streakOn(h, d)` over the member's habits of type `T`; 0 when none |
| Longest run in range | The highest streak trend value of the type in the range |
| Best streak (type `T`) | `max(max longestStreak over habits of T, longest run in range)` |
| Completion rate | `null` when `done + missed = 0`; otherwise `floor((200 × done + total) / (2 × total))` with `total = done + missed`: the percentage rounded to the nearest, halves up |

**Case format (`cases.json`):** `{ "members": [...], "rates": [...], "policy": [...] }`.
- **Member case:** `name`, `habits` (`[{ habitId, activityType }]`), `changes` (`[{ habitId, date,
  status }]`, in order; later wins), `range` (`from`, `to`), and `expected`: `runs` (per habit),
  `days` (`[{ date, activityType, done, missed }]`, non-zero only) and `trend` (`[{ activityType,
  date, streak }]`, non-zero only).
- **Rate case:** `done`, `missed`, `expected` (integer or `null`).
- **Policy case:** `name`, `buckets` (`[{ date, activityType, contributors: [ids], done, missed }]`),
  `range`, optional `activityType`, and `expected` in the response's shape: `total`, `days` and
  per-type `total` and `days` (section 9).

**Minimum cases:** one done day; done then corrected to missed; missed then done; two habits of one
type on one day; a backfilled day that joins two runs; a missed day that splits a run; a run that
starts before the range; a day of another type; a completion with no entries; rates 0/0, 1/2 (50),
1/3 (33), 2/3 (67), 1/8 (13); policy: 2 vs 3 contributors, all-types combining a shown and a
withheld type, a range total over shown and withheld days, a member counted once across two days,
an empty range.

## 7. Processing (`AggregatorProcessing`)

What `analytics-aggregator` does per event (research R4). Reads are consistent. `HabitRuns` is read
first, then everything it guards.

| Event | Reads | Result | Writes (one transaction, plus the module's record) |
|---|---|---|---|
| `ActivityLogged` | `HabitRuns`, `HabitDayStatus` for (habit, date) | `stale` if not newer (section 2). Otherwise `applied` | `HabitRuns`: `runs = setDay(runs, date, status = done)`, `activityType` if absent, `version + 1`. `HabitDayStatus`: Put. `MemberDay` (`date`, `activityType`): `ADD done :dd, missed :dm`. `TeamBucket` (`teamId`, `date`, `activityType`): `ADD done :dd, missed :dm, contributors {userId}` |
| `StreakUpdated` | `HabitRuns` | `stale` if not newer than `streakChangedAt`/`streakEventId`. Otherwise `applied` | `HabitRuns`: `longestStreak`, `streakChangedAt`, `streakEventId`, `version + 1`; created without `activityType` and with `runs = []` when absent |
| `HabitCompleted` | `HabitRuns` | `unchanged` if `completedOn` is set. Otherwise `applied` | `HabitRuns`: `completedOn`, `activityType` if absent, `version + 1`. `MemberDay` (`completedOn`, `activityType`): `ADD completed 1` |

**Deltas:** with `old` the stored status (or none) and `new` the event's status,
`dd = [new = done] − [old = done]` and `dm = [new = missed] − [old = missed]`, each −1, 0 or 1.

**Transaction size:** at most 5 items (4 writes and the record), far below 100.

## 8. Team access (`TeamAccess`, service `Application/Privacy`)

| Caller | May read team `t` when |
|---|---|
| `admin` | always |
| `manager` | `t = team_id` or `t = managed_team_id` |
| `employee` | `t = team_id` |

Anything else is `403` `TeamNotAllowed` ("You can't view this team's analytics."), whether or not
the team exists (research R8). Own analytics take no team or user parameter.

## 9. Read models and the team aggregate policy (`TeamAggregatePolicy`, service `Application/Privacy`)

**Own analytics (`MemberAnalytics`, `getMyAnalytics`)**, built from the member's `MemberDay` items
in the range and their `HabitRuns` items (those with an `activityType`):

| Field | Rule |
|---|---|
| `from`, `to`, `activityType` | As requested (`activityType` `null` for all types) |
| `total` | `MemberFigure` over the selected types and the range |
| `days` | One `MemberDayFigure` per date from `from` to `to`, over the selected types |
| `activityTypes` | All five types in canonical order, or only the filtered one. Each: `activityType`, `total`, `days` (as above, for that type), `streakTrend` (one `{ date, streak }` per date), `longestRunInRange`, `bestStreak` |
| `MemberFigure` | `done`, `missed`, `completionRate` (section 6, `null` with no entries), `completed` |
| `MemberDayFigure` | `MemberFigure` plus `date` |

**Team analytics (`TeamAnalytics`, `getTeamAnalytics`)**, built from the team's `TeamBucket` items
in the range, every figure through `TeamAggregatePolicy`:

| Rule | Definition |
|---|---|
| `MinimumGroupSize` | 3 (system design Q7). Returned as `minimumGroupSize` so the app can say it |
| Bucket `(date, type)` | Shown when `|contributors| ≥ 3`; otherwise withheld. A missing item is a withheld bucket |
| Shown figure | `withheld: false`, `contributors` (≥ 3), `done`, `missed`, `completionRate` (section 6; never `null`, since `done + missed ≥ 3`) |
| Withheld figure | `withheld: true`, and `contributors`, `done`, `missed`, `completionRate` all `null` |
| Combined figure over buckets `S` | Let `S'` be the shown buckets of `S`. Withheld when `S'` is empty. Otherwise `done = Σ done`, `missed = Σ missed`, `contributors = |∪ contributors|` over `S'` |
| `days[d]` | Combined over the selected types' buckets of day `d` |
| `activityTypes[T].days[d]` | The bucket `(d, T)` itself |
| `activityTypes[T].total` | Combined over `T`'s buckets in the range |
| `total` | Combined over every selected bucket in the range |

No response field carries a member ID. The `contributors` sets are read only to count unions.

## 10. Validation rules (`FieldRule`)

These follow slice 6's data model section 13.

| Field | Operation | Rule | Message |
|---|---|---|---|
| `today` | both | required, `YYYY-MM-DD`, from `utcToday − 1` to `utcToday + 1` | "Send today's date from your device." |
| `from` | both | required date, `>= today − 365` | "Analytics go back 365 days." |
| `to` | both | required date, `>= from`, `<= today`, at most 90 days counting both ends | "End on or after the start date." / "The range can't end after today." / "Choose at most 90 days." |
| `activityType` | both | optional, one of the activity types | as slice 4 |
| `teamId` | `getTeamAnalytics` | a UUID (route constraint) | `404` otherwise |

## 11. Events consumed and routing rules (`RoutingRule`)

Consumed, schemas unchanged: `ActivityLogged`, `StreakUpdated`, `HabitCompleted`. Published: none.

`contracts/events/routing.json` gains three rules (FR-019), in the task that registers
`analytics-aggregator` in the dispatcher (research R11):

| `name` | `source` | `detailType` | `targets` |
|---|---|---|---|
| `activity-logged-to-analytics-aggregator` | `teampulse.tracking` | `ActivityLogged` | `analytics-aggregator` |
| `streak-updated-to-analytics-aggregator` | `teampulse.tracking` | `StreakUpdated` | `analytics-aggregator` |
| `habit-completed-to-analytics-aggregator` | `teampulse.habit` | `HabitCompleted` | `analytics-aggregator` |

The five existing rules are unchanged. Still unrouted: `HabitCreated`, `HabitArchived`,
`ChallengeProgressUpdated`, `BadgeAwarded` (slice 8).

## 12. Log events (`LogEvent`)

These extend slice 6's data model section 16, under the same privacy rule.
- **What entries may carry:** opaque IDs (user, team, habit, event) and counts of items or events.
- **What they never carry:** a habit name, an activity type, a status, an entry's date, or any count,
  rate or streak value of a member or a bucket (FR-032).

| `eventName` | Emitter | `level` | `fields` | `when` |
|---|---|---|---|---|
| `team_analytics_read` | insight | Information | `teamId` | A team read was answered (who read it is the entry's caller context) |
| `team_analytics_refused` | insight | Information | `teamId` | `TeamAccess` refused it (`403`) |
| `analytics_read_failed` | insight | Warning | `kind` = `timeout` \| `unreachable` \| `missing_table` \| `error` | A read ended in `503` |
| `event_processed` | analytics-aggregator | Information | as slice 5, `outcome` = `applied` \| `stale` \| `unchanged` \| `duplicate` | Every handled event |

Slice 5's `event_rejected`, `consumer_conflict_retry` and delivery events apply unchanged.

## 13. Configuration settings (`ConfigurationSetting`)

| `name` | `consumer` | `secret` | `localSource` | `awsSource` | `required` |
|---|---|---|---|---|---|
| `AWS_REGION` | insight | no | Compose env (`us-east-1`) | ECS env | yes |
| `UserDaily__TableName` | insight | no | default | default | no (default `insight-user-daily`) |
| `UserDaily__ServiceUrl` | insight | no | Compose env (`http://dynamodb-local:8000`) | **unset** | no. When set: placeholder credentials (D24) |
| `UserDaily__TimeoutMs` | insight | no | Compose env (`5000`) | default | no (default `2000`, range 200–10000) |
| `TeamDaily__TableName`, `__ServiceUrl`, `__TimeoutMs` | insight | no | as `UserDaily__*` | as `UserDaily__*` | no (default table `insight-team-daily`) |
| `ANALYTICS_AGGREGATOR_TABLE_NAME` | analytics-aggregator | no | Compose env on the dispatcher (`insight-user-daily`) | Lambda env | yes |
| `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` | analytics-aggregator | no | Compose env on the dispatcher (`insight-team-daily`) | Lambda env | yes |
| `ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL` | analytics-aggregator, dispatcher | no | Compose env (`http://elasticmq:9324/000000000000/analytics-aggregator-dlq`) | Lambda env | yes |
| `INSIGHTS_LOAD_MEMBERS` | smoke | no | `.env` (default `10`) | n/a | no |

No new secrets.

## 14. App state (`AppAnalyticsState`)

Each page owns its state as runes, as in slices 4 to 6.
- **Filters (both pages):** `$state<{ activityType?: ActivityType; range: '7' | '30' | '90' |
  'custom'; from?: string; to?: string }>`, mirrored into the URL (`activityType`, `range`, `from`,
  `to`). `range` other than `custom` derives `from` and `to` from the device's today. Default
  `range = '30'`, all types.
- **`/analytics`:** `mine` (`$state<MemberAnalytics | null>`) with `mineState`, and `team`
  (`$state<TeamAnalytics | null>`, the session's `teamId`) with `teamState`. States: `'loading' |
  'ready' | 'unavailable' | 'forbidden'`.
- **`/manager`:** `teamId`: the session's `managedTeamId` for managers; for administrators the
  `team` URL parameter, chosen from `allTeams()`. `team` with `teamState` as above.
- **Derived:** chart series (`$derived`) from the response, through `#lib/analytics.ts`, which maps
  figures to points without computing any figure (FR-028): a withheld figure becomes a withheld
  point, a `null` completion rate a gap.
