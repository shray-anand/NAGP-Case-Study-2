# Research: Insights and the Manager View

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open: the spec's one open question (how combined team figures resist subtraction) was settled
in its clarification session. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

The rule from slice 2 still applies: a pin must be a stable release at least two weeks old. Every
library this slice needs is already pinned (R1).

## R1. New pins

- **Decision:** none.
  - **.NET:** Insight uses `TeamPulse.BuildingBlocks` and `TeamPulse.BuildingBlocks.DynamoDb` (D24),
    so `AWSSDK.DynamoDBv2` 4.0.110.3 comes in through the library. Its tests use
    `Testcontainers.DynamoDb` 4.16.0 through `TeamPulse.BuildingBlocks.Testing`. No EF Core, no
    Npgsql, no EventBridge: Insight owns no Postgres database and publishes nothing.
  - **Node:** `analytics-aggregator` uses the `@aws-sdk/*` 3.1169.0 clients through
    `@teampulse/lambda-shared`, and `testcontainers` 12.2.1 in its integration tests, exactly like
    `challenge-processor`.
  - **App and library:** no new packages. `tp-trend-chart` draws plain SVG.
- **Rationale:** the trend chart shows at most five series of at most 90 points. A charting library
  would be larger than the component, and would bring its own colours, which the constitution wants
  defined once, as library tokens.
- **Alternatives considered:** a charting library (Chart.js, uPlot, D3) inside the Stencil
  component. Each brings its own theming and canvas or DOM model, and at this size buys nothing a
  hand-written SVG path doesn't do.

## R2. The Insight service's shape: a query model

- **Decision:** Insight stays a **query model** (D16, section 3.1). It has no aggregates, no
  repositories and no domain events, so it gets no `Domain/` folder. It uses the other three folders
  of the domain-model services, with the same rules, so the codebase reads the same everywhere:
  - `Application/`: one handler per use case (`GetMyAnalytics`, `GetTeamAnalytics`), returning
    `Result<T>`, with `Abstractions/` (the two store ports and their exception), `<Feature>/Queries/`,
    `<Feature>/Models/` and `Validation/`. The rules this service owns live in
    `Application/Privacy/`: **`TeamAggregatePolicy`**, the one explicit policy class for the
    minimum group size (R7), and `TeamAccess`, who may read which team (R8). The streak trend's
    read-off rule lives in `Application/MemberAnalytics/StreakTrend` (R5).
  - `Infrastructure/`: the two DynamoDB stores behind application ports, registered with
    `AddTeamPulseDynamoStore<TMarker>(section, defaultTable)` (D24).
  - `Api/`: `Api/MemberAnalytics/` and `Api/TeamAnalytics/`, each with `Contracts/`.
  - Root namespace stays `TeamPulse.Insight`: there is no `Insight` type for it to hide (unlike
    `TeamPulse.Habit` and `TeamPulse.Challenge`).
- **Rationale:** the service reads projections that its consumer keeps up to date, applies one
  privacy policy and shapes responses. Aggregates would protect no invariant here, which is why D16
  chose a query model. Keeping the policy as a plain class in `Application/` still gives the
  constitution's "unit tests cover aggregation rules" gate a host-free target.
- **Alternatives considered:**
  - **A `Domain/` folder for the policy:** it would hold one class and no aggregate, and suggest a
    domain model where D16 rejected one.
  - **Endpoints that read DynamoDB directly:** the policy would end up inside the endpoint mapping,
    where it is hard to unit test and easy to bypass with a second endpoint.

## R3. Two tables, as the system design lists them

- **Decision:** Insight's analytics live in the two tables section 3 already names, both owned by
  Insight, with keys `pk` and `sk` and TTL attribute `expiresAt`, like `tracking-streaks` and
  `challenge-progress`:

  | Table | Holds | Read by the service | Written by |
  |---|---|---|---|
  | `insight-user-daily` | Per member: habit runs, habit day statuses, member days; plus the aggregator's processed-event records | `getMyAnalytics`, keys from `sub` only | `analytics-aggregator` |
  | `insight-team-daily` | Per team: day buckets per activity type | `getTeamAnalytics` | `analytics-aggregator` |

  - **One transaction across both tables:** the consumer module's `ctx.tableName` is
    `insight-user-daily`, where it writes the processed-event record. The aggregator names
    `insight-team-daily` in its team bucket writes. `TransactWriteItems` accepts items from several
    tables of one account and region, and the module passes each write's `TableName` through
    unchanged, so the bucket commits in the same transaction as the record (D21). **No change to
    the shared module.**
  - The second table name is a function setting, `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME`, read with
    the module's `requireSetting(functionSettingName(...))`.
  - No new decision is needed: this is what section 3 and the IAM row in 9.2 ("Read `insight-*`")
    already say.
- **Rationale:**
  - **Privacy by structure:** the team read path queries only `insight-team-daily`, which holds no
    member figures. A bug in a team read can't return a member's day, because no such item is in the
    table it reads. Principle I is enforced in the policy and, again, in where the data lives.
  - **Different shapes and owners of access:** member items are read by their owner only, team
    buckets by up to a team's members, managers and administrators. In AWS the two can later get
    different capacity without touching the other.
  - Slice 6's reason for one table (D23) was that the shared module had one table per consumer and
    the processed-event record must commit with the change. Both still hold here: the record lives
    in the user table and the bucket joins the same transaction.
- **Alternatives considered:**
  - **One table, as D23 did for Challenge:** individual and team items side by side, separated only
    by key prefixes in the read code. It saves one bootstrap entry, and gives up the structural
    separation above.
  - **A third table for the consumer's working state** (day statuses and runs): working state and
    member days are always written together and keyed by member, so splitting them adds a table for
    nothing.

## R4. Processing the three events

- **Decision:** `analytics-aggregator` (Insight's boundary, D9) accepts `ActivityLogged`,
  `StreakUpdated` and `HabitCompleted` and **publishes nothing**. It never reads another service's
  store and calls no service (FR-015, FR-018). Item formats: [data model](data-model.md) sections 1
  to 5.
  - **The habit item is the guard.** Every event that changes a habit's state reads its `HabitRuns`
    item (`USER#<userId>` / `RUNS#<habitId>`) **first**, with a consistent `GetItem`, and writes it
    back with `version + 1`, conditioned on the version read (or `attribute_not_exists(pk)` when it
    was absent). Slice 6's R19 found the read-skew trap: the versioned item must be read before the
    data it guards, so any change committed in between fails the condition.
  - **`ActivityLogged` (`userId`, `teamId`, `habitId`, `activityType`, `status`, `activityDate`):**
    1. Read `HabitRuns`, then the habit's `HabitDayStatus` for that date.
    2. If the incoming change is not newer than the stored one (envelope `occurredAt`, then
       `eventId`, slice 5's rule), the outcome is `stale` and nothing is written.
    3. Work out the deltas from the **stored** status, not from the event's `previousStatus`, which
       describes Tracking's order, not the order the aggregator saw:
       `done += [new = done] − [old = done]`, `missed += [new = missed] − [old = missed]`.
    4. Write, in one transaction: `HabitRuns` (the run intervals with the day added or removed,
       `activityType`, `version + 1`); `HabitDayStatus` (status, `changedAt`, `eventId`);
       `MemberDay` (`ADD done, missed`); `TeamBucket` (`ADD done, missed`, and `ADD contributors`
       the member's ID); plus the module's processed-event record. Five items.
    5. A newer change with the same status still rewrites the status item and bumps the version, so
       a later out-of-order event compares against the right `changedAt` (slice 6's R19).
  - **`StreakUpdated` (`userId`, `habitId`, `currentStreak`, `longestStreak`):** read `HabitRuns`.
    If this update is not newer than the stored `streakChangedAt`/`streakEventId`, it is `stale`.
    Otherwise set `longestStreak`, `streakChangedAt`, `streakEventId`, `version + 1`. When the habit
    item doesn't exist yet (the update overtook its `ActivityLogged`), create it without an activity
    type. The next `ActivityLogged` for the habit sets it (US3 scenario 4). One write, even when the
    value is unchanged, so the ordering metadata stays right.
  - **`HabitCompleted` (`userId`, `habitId`, `activityType`):** read `HabitRuns`. If `completedOn`
    is set, `unchanged`. Otherwise set `completedOn` (the UTC date of the envelope's `occurredAt`,
    R6), `activityType` if absent and `version + 1`, and `ADD completed 1` on the `MemberDay` for
    that date and type.
  - **Empty results commit nothing** (slice 6's R12): `stale` and `unchanged` return no writes, and
    state only moves forward (statuses by `occurredAt`, completion once), so a redelivery is again
    a no-op.
- **Why the counters are exact:** every counter change is applied in the same transaction as the
  habit item's version check and the processed-event record. A repeat is caught by the record, a
  concurrent change to the same habit by the version, and a stale change by `changedAt`. Counters on
  different habits commute (`ADD`). The contributor set only grows: entries can't be deleted
  (slice 4), so a member who logged a type on a day stays a contributor, and adding an ID that's
  already in the set changes nothing.
- **Rationale:** the same "record the day status, apply deltas under a version guard" pattern as
  both existing processors, with the per-habit item as the lock instead of slice 6's per-member
  lock, because nothing here spans habits of one member except commutative counters.
- **Alternatives considered:**
  - **Counters straight from `previousStatus`:** order-dependent. A `missed → done` change that
    overtakes `null → missed` would count `done` and then `missed`.
  - **A member lock as in slice 6:** serialises every habit of a member for no gain. Member-day and
    team counters are `ADD`s, and DynamoDB already cancels concurrent transactions that touch the
    same item (`TransactionConflict`), which the module retries.
  - **Recomputing a member day from all its status items on every event:** a Query per event for the
    same result the delta gives.

## R5. The streak trend

- **Decision:**
  - **Definition (FR-004):** for a habit and a day `d`, the length of the run of consecutive done
    days that **ends on `d`** (0 when `d` isn't done), exactly as slice 5's streak rules define a
    run: a `missed` or unlogged day ends it. Per activity type and day, the trend is the highest
    value among the member's habits of that type. The **longest run in the range** is the highest
    trend value in the range. A run that started before the range counts its days before the range
    too.
  - **The consumer keeps each habit's runs.** `HabitRuns.runs` is the habit's done days as a sorted
    list of non-overlapping intervals `[start, end]`. Setting a day to done inserts it and merges
    with neighbours. Setting it to missed removes it and may split a run. The list is the done-day
    set, so it needs no other read. Intervals that end more than 400 days ago are dropped on each
    write (R10).
  - **The service reads the trend off the runs.** For each day of the range, the value is
    `d − start + 1` for the interval containing `d`, else 0. This is a lookup in a projection the
    consumer maintains, like Tracking's read-side lapse rule, not aggregation in the request path
    (Principle IV). It lives in `Application/MemberAnalytics/StreakTrend`.
  - **Best streak ever:** the highest `longestStreak` among the type's habits, from the latest
    `StreakUpdated` per habit, which covers history from before the consumer's retained days. The
    service shows `max(bestStreak, longestRunInRange)`, so the two figures never contradict each
    other.
  - **No change to `StreakUpdated`:** the habit item is keyed by `habitId` under the member, and
    whichever of `ActivityLogged` or `HabitCompleted` arrives first sets its activity type. A habit
    item without a type yet is ignored by reads until it has one. The spec allowed an additive
    contract change (FR-030); none is needed.
  - **Rules written once:** `backend/services/insight/analytics-rules/README.md` with `cases.json`
    (data model section 6). The aggregator's tests check run maintenance and member-day counts
    against the cases. The service's tests check the trend read-off and completion rates against
    the same cases.
- **Rationale:** runs give FR-004's exact definition for every day, including after a backfill
  joins two runs, with one small item per habit. The read is a handful of items (one per habit).
- **Alternatives considered:**
  - **Trend points from `StreakUpdated` alone:** it carries no date. Even with the latest done day
    added to it, a backfill that joins two runs updates only the newest day. The days in between
    keep stale values, and a backfilled day itself never gets a point.
  - **A stored trend value per habit and day:** a backfill rewrites every later day of the joined
    run, up to the transaction limit of 100 items for a long run.
  - **A day map inside the habit item:** a year of days is about 35 KB, rewritten on every log. In
    AWS that costs about 70 write units per transaction, against the free tier's 25 provisioned
    units. Small per-day status items keep each write under 1 KB.

## R6. Member figures: completion rate, completions, empty days

- **Decision:**
  - **Completion rate:** `done / (done + missed)` as a whole percentage, **rounded to the nearest,
    halves up**, computed by the service from the counts, never stored. No value (`null`) when both
    counts are 0 (FR-002). Every figure, daily or combined, is computed from its own counts, so a
    total is never an average of rounded daily rates.
  - **Habits completed:** counted on the UTC date of the `HabitCompleted` envelope's `occurredAt`,
    in the `MemberDay` of the habit's activity type (spec Assumptions). Slice 6 chose the same date
    for badges awarded without an activity date.
  - **Days with no entries** (FR-003): returned in the daily series with `done = 0`, `missed = 0`
    and `completionRate = null`. The service fills every date of the range, so the app never
    invents days.
  - **Activity types:** every response lists all five types in the canonical order, or only the
    filtered one, so the app's layout is stable. The list is copied into `insight.yaml` and checked
    against `habit.yaml` by a test, as in slice 6.
- **Rationale:** logged days are the only days the platform knows about (slice 4). Rounding to the
  nearest is what people expect from a percentage on a chart. A total computed from its counts is
  the only total that stays consistent with the daily figures.
- **Alternatives considered:** a rate against every active-habit day, which would need habit
  lifecycles the consumer doesn't receive, and would count every forgotten day as missed; storing
  rates, which would make every correction rewrite them.

## R7. Team buckets and the minimum group policy

- **Decision:**
  - **Bucket:** one team, one calendar day (the member's `activityDate`), one activity type
    (`TeamBucket`, data model section 5). It holds `done`, `missed` and `contributors`, the set of
    member IDs with at least one entry of that type that day.
  - **`TeamAggregatePolicy` (`Application/Privacy/`)** is the only code that decides what a team
    reader sees. Every team figure is built through it (FR-011):
    - `MinimumGroupSize = 3` (system design Q7).
    - **A bucket is shown** when `|contributors| ≥ 3`. Otherwise it is **withheld**: `withheld:
      true`, and every figure, including the contributor count, is `null`. **A bucket with no data
      is withheld too**, indistinguishable from one with 1 or 2 contributors. Otherwise a team of 3
      could read "0 contributors" and learn that each of the other two didn't log that day.
    - **Combined figures** (a day across activity types, a type across the range, the range across
      everything) are built **only from shown buckets**: `done` and `missed` are their sums, and
      `contributors` is the size of the union of their contributor sets. A combined figure with no
      shown bucket is withheld (FR-014, clarification). Every number a reader sees is therefore a
      sum of buckets they can also see, so subtracting two responses can't recover a withheld bucket,
      across activity types or across overlapping ranges.
  - **Contributor sets never leave the service.** They exist so combined contributor counts are
    exact (a member logging on two days counts once). The contract forbids member IDs in any
    response, and the privacy tests scan every team response for UUIDs other than the team's.
  - **Residual disclosure, accepted and documented:**
    - **Own-subtraction:** a reader who contributed to a shown bucket can subtract their own entries
      and learn the combined entries of the other two or more. The minimum group size of 3 exists
      so that this never isolates one person (system design Q7).
    - **Participation patterns:** the distinct-contributor count of overlapping combined figures
      can differ by one. For example, the week's contributors minus the first six days'
      contributors shows that one member who logged on day 7 didn't log earlier. It reveals that
      someone logged, never what they logged, and only among shown buckets. Withholding combined
      contributor counts would remove it, at the cost of FR-014's requirement that combined figures
      carry their contributor count.
- **Rationale:** checking each figure on its own would let anyone subtract the all-types figure from
  the shown type figures, or one range from an overlapping one (the spec's clarification). Building
  combined figures only from shown buckets closes that with no secondary-suppression search, and the
  policy stays one small, exhaustively testable class.
- **Alternatives considered:**
  - **Each figure checked against its own contributor count:** simplest, and open to subtraction
    (clarification option B).
  - **Weekly buckets:** fewer withheld buckets in small teams, but a coarser trend and buckets that
    don't line up with a date range (clarification option C).
  - **Contributor counters instead of sets:** exact per bucket, but combined figures would need
    either a union (impossible from counts) or a sum that counts a member once per day.
  - **Keyed hashes of member IDs in the sets:** hides the IDs from someone reading the raw table,
    who can already read `insight-user-daily`. It adds a key to manage and protects nothing extra.

## R8. Who may read what

- **Decision:**
  - **Own analytics:** keyed only by the token's `sub`. No operation takes a user identifier
    (FR-001). A path that would carry one (for example `/api/insights/users/{id}`) doesn't exist,
    so it answers `404`, like every unknown route.
  - **Team analytics (`TeamAccess`, FR-007):** allowed when the caller is an `admin`; or the
    caller's `team_id` equals `teamId`; or the caller is a `manager` whose `managed_team_id` equals
    `teamId`. Otherwise `403`, with the same problem for every refused team, existing or not.
    Insight knows nothing about which teams exist, and needs to know nothing.
  - **Managers who belong to a different team** than the one they manage may read both: their own
    as a member, and the managed one as its manager (slice 3 allows either).
  - **Administrators** may read any team, one at a time. An unknown team has no buckets, so every
    figure is withheld.
  - The checks run on every request from `CallerContext` (D19), which already carries
    `ManagedTeamId` for managers.
- **Rationale:** exactly system design section 5's row. Insight never calls Identity: the claims
  carry everything, and a session's role and managed team change at the next sign-in (slice 3).
- **Alternatives considered:** answering `404` for teams the caller may not read. `403` is honest
  about the role rule and reveals nothing, since Insight doesn't know whether the team exists.

## R9. Operations and dates

- **Decision:** two operations in [`contracts/openapi/insight.yaml`](../../contracts/openapi/insight.yaml):

  | Operation | Path | Who | Success | Errors |
  |---|---|---|---|---|
  | `getMyAnalytics` | `GET /api/insights/me?today&from&to&activityType` | any role | 200 `MemberAnalytics` | 400, 401, 503 |
  | `getTeamAnalytics` | `GET /api/insights/teams/{teamId}?today&from&to&activityType` | `TeamAccess` | 200 `TeamAnalytics` | 400, 401, 403, 404, 503 |

  - **`today`:** required, the caller's calendar day, accepted from one day before to one day after
    the service's UTC date, as in slices 4 to 6.
  - **Range (FR-006):** `from` and `to` required. `from <= to`; `to <= today`; at most 90 days
    counting both ends; `from >= today − 365`. Each failure is a `400` with a message per field
    (data model section 10).
  - **`activityType`:** optional, one of the five types.
  - **One read per operation and store:** `getMyAnalytics` runs one Query for the member's days in
    the range and one for their habit items. `getTeamAnalytics` runs one Query for the team's
    buckets in the range. Pages are followed. A store failure is `503`
    (`AnalyticsUnavailable`), through `DynamoStore<TMarker>.ReadAsync` (D24).
- **Rationale:** one call fills each page, and the app needs no client-side aggregation (FR-028).
- **Alternatives considered:** separate summary, series and streak operations. Three round trips
  per filter change, against SC-008's 1 second.

## R10. Retention

- **Decision:** analytics are requested for at most the last 365 days (FR-006) and kept for **400
  days** (FR-022):
  - `HabitDayStatus`, `MemberDay` and `TeamBucket`: `expiresAt` = their date + 400 days.
  - `HabitRuns`: `expiresAt` = the time of its last write + 400 days. Intervals ending more than 400
    days before the write are dropped.
  - Processed-event records keep the module's TTL.
- **Rationale:** 35 days of margin past the readable window covers slice 4's 7-day logging window
  and any late correction. Nothing is kept longer than the product can show.
- **Alternatives considered:** no TTL. The tables would grow forever with data nobody can request.

## R11. Routing and the dispatcher, beside slice 8

- **Decision:**
  - **`routing.json` gains three rules,** one per event, each targeting `analytics-aggregator`:
    `activity-logged-to-analytics-aggregator`, `streak-updated-to-analytics-aggregator` and
    `habit-completed-to-analytics-aggregator` (FR-019). The existing five rules are unchanged. One
    rule per consumer and event is slice 6's pattern (its R11), so no existing rule is edited.
  - **When the rules land:** with the task that registers the function. The dispatcher refuses to
    start when a target has no handler or no dead-letter queue URL (`checkTargets`).
  - **What changes in the dispatcher (FR-020): registration only.**
    - `src/functions.ts`: one entry in `FUNCTIONS`.
    - `package.json`: the `@teampulse/analytics-aggregator` dependency. `Dockerfile`: copy the new
      workspace.
    - `compose.yaml`: `ANALYTICS_AGGREGATOR_TABLE_NAME`, `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` and
      `ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL`.
    - `infra/local/dynamodb/tables.json`: the two tables. `infra/local/elasticmq/elasticmq.conf`:
      `analytics-aggregator-dlq`.
    - **Untouched:** `delivery.ts`, `put-events.ts`, `routing.ts`, `dead-letters.ts`, `server.ts`
      and the scheduling code slice 8 changes. A review check in tasks confirms the diff touches
      none of them.
  - **Merge points with slice 8:** both branches add entries to `routing.json`, `elasticmq.conf`,
    the dispatcher's environment in `compose.yaml` and possibly `functions.ts`, `package.json` and
    the `Dockerfile`. Each change here is an added entry or line, never an edit of an existing one,
    so the merge is a union. Whichever branch merges second reruns the dispatcher's tests and `smoke
    all`.
  - **The `dispatcher` smoke check:** its sample event is `HabitArchived`, which this slice leaves
    unrouted. No change.
- **Rationale:** the dispatcher's design already separates the registry from delivery. Keeping to
  additions makes the parallel branch's merge mechanical.
- **Alternatives considered:** one rule per event with several targets. It would edit slice 5's and
  6's rules, which is the kind of overlapping change the parallel branch makes risky.

## R12. Throughput and contention on the local platform

- **Decision:**
  - **Writes per logged day:** the aggregator adds **1 transaction** per `ActivityLogged` (five
    small items) and 1 per `StreakUpdated` that isn't stale. It publishes nothing, so it never
    marks a record sent. For a member in no challenge, that makes `streak-processor` 1–2,
    `challenge-processor` 1 (its lock and day item, slice 6's R14) and the aggregator 2: about 5
    writes per logged day, against DynamoDB Local's 8–16 a second (slice 5's R17). An enrolled
    member adds one more.
  - **The hot item:** a team's bucket for the day and type. Members of one team logging the same
    type at the same moment conflict on it (`TransactionConflict`). The module re-runs `process` up
    to 3 times with jitter, then the dispatcher retries after 2 s and 4 s, as for slice 6's team
    standings.
  - **Load target:** `insights-load` uses 10 members in one fresh team (`INSIGHTS_LOAD_MEMBERS`),
    each logging today as done through Tracking at once. It measures:
    - own analytics including the day within 5 s at p95 (SC-001);
    - the team bucket shown within 5 s of the third member's log (SC-002), sampled once per
      bucket: the burst's exercise bucket, then one bucket for each of the other four types,
      logged at once by three of the members after the burst;
    - the bucket counting all members within 10 s;
    - a 90-day own and team view at p95 under 1 s, after 90 days are seeded on the bus for one
      member and two types (SC-008).
  - **Risk:** SC-001 sits close to DynamoDB Local's ceiling, because the aggregator's
    `ActivityLogged` write lands in the same burst as the streak and challenge writes, while its
    `StreakUpdated` write comes a little later and doesn't delay the measured figure. The load
    members join no challenge. If `insights-load` still misses 5 s on a fresh stack, the task
    records the measurement in research (as slice 6's R19 did) rather than tuning the check, and
    the AWS figure is set in slice 9.
- **Rationale:** one write per event is the minimum for exactly-once counters (D21). Slice 6 found
  p95 3.9 s with four writes per logged day.
- **Alternatives considered:** batching team bucket updates in a second, scheduled pass, which
  takes the hot item out of the request burst but adds a scheduled job, a second consistency model
  and a lag the spec's 5 seconds doesn't allow.

## R13. The app

- **Decision** ([contracts/web-routes.md](contracts/web-routes.md)):
  - **`/analytics`** (every role): the member's own figures, then "Your team" (their `team_id`,
    US4). Filters: activity type (all or one) and range (last 7, 30 or 90 days, or custom `from`
    and `to`), default last 30 days and all types, mirrored into the URL with `#lib/url-filters.ts`
    and `goto(…, { replace: true, reset: false })` (SvelteKit 3; see R18). Each change re-reads with a
    250 ms debounce, and stale responses are dropped, as in slice 6.
  - **`/manager`** (managers and administrators; the system design's route name, shown as "Team
    view"): the same filters. Managers see their `managedTeamId`. Administrators choose a team
    from `allTeams()` (slice 3's public list), mirrored as `team` in the URL. Employees who open it
    are sent to `/analytics`, like the admin guard sends non-administrators to `/`. The service
    still enforces access (FR-024).
  - **Navigation:** "Analytics" for every role after "Challenges"; "Team view" for managers and
    administrators.
  - **No watching:** analytics pages are read on load and on filter changes. Nothing on them is the
    immediate result of an action taken on that page, so slice 5's short re-read loop isn't needed.
  - **Unavailable (FR-029):** a `503` or network failure marks only the affected section (own or
    team) unavailable, with a retry button. A `403` on the team section (a stale session after a
    role change) shows "You can't view this team's analytics."
  - **Generated types:** `generate` adds `contracts/openapi/insight.yaml` →
    `src/lib/api/generated/insight.d.ts`.
  - **Display rules (FR-026, FR-028):** the app turns response figures into chart series without
    computing any figure. Withheld figures become withheld points, never zeros. A page with any
    withheld figure shows: "Figures from fewer than 3 people are hidden to protect individuals.
    Totals include only the figures shown."
- **Rationale:** the same patterns as slices 4 to 6, and the routes section 8 already names.
- **Alternatives considered:** one page with a role switch. Two routes keep the manager's page free
  of anything personal, and match the role-filtered navigation.

## R14. `tp-trend-chart` and its tokens

- **Decision** ([contracts/ui-components.md](contracts/ui-components.md)): a new Stencil component
  that draws one to five series over dates as an inline SVG line chart (or columns, `kind="bar"`):
  - **Gaps, not zeros:** a `null` value breaks the line. A **withheld** point is drawn as a hatched
    band across the plot's height with no value, and named in the legend ("Not enough
    contributors").
  - **Accessible:** the SVG has `role="img"` and the `caption` as its name. A "Show values" toggle
    reveals a real `<table>` with one row per date and one column per series, where withheld values
    read "hidden" and missing ones "no entries" (FR-027's text alternative). Series are told apart
    by colour and by marker shape, never by colour alone.
  - **States:** `ready`, `loading`, `empty` (with `empty-text`) and `unavailable`, like
    `tp-leaderboard`.
  - **Tokens, defined once in `tokens.css`:** `--tp-color-trend-1` to `--tp-color-trend-5` (one per
    activity type, in the canonical order, so a type has the same colour everywhere),
    `--tp-color-trend-grid`, `--tp-color-trend-axis-text` and `--tp-color-trend-withheld`. The
    contrast test requires 3:1 against the surface for series, withheld marks and the grid's
    neighbours (WCAG 1.4.11, non-text contrast), and 4.5:1 for axis text. The colour values are
    chosen in the implementation task as one validated palette.
- **Rationale:** the constitution names trend charts as a library component. SVG keeps it
  dependency-free, and the table gives screen readers and keyboard users every number.
- **Alternatives considered:** `<canvas>`: no accessible structure without a parallel DOM, and
  harder to test with `@stencil/vitest`.

## R15. Testing

- **Insight service (.NET, xUnit v3):**
  - **Unit (no host, no store):** `TeamAggregatePolicy`: thresholds at 0, 2 and 3 contributors;
    combined figures from mixed shown and withheld buckets; union counting; a combined figure with
    no shown bucket; and a **subtraction property test** (random buckets, every pair of combined
    figures, never recovering a withheld bucket). Also `TeamAccess` (every role × own, managed and
    other team), `StreakTrend` and completion rates against `analytics-rules/cases.json`, the range
    rules, and the rounding.
  - **Integration (`WebApplicationFactory` + `DynamoDbContainerFixture`):** items seeded in the data
    model's formats. Both operations and their validation; `503` with the store stopped; endpoint
    enumeration (every operation needs a session; no operation takes a user ID; unknown paths such
    as `/api/insights/users/{id}` answer `404`).
  - **Privacy matrix (FR-031, SC-006, SC-007):** employee, manager (own team, managed team, other)
    and administrator tokens against both operations. No team response carries a UUID but the team
    ID. No bucket under 3 shows a figure. Every combined figure equals the sum of the shown buckets
    it covers. A manager gets nobody's own analytics but their own.
  - **Contract tests:** both operations' responses against `insight.yaml` (`ContractSchema`). The
    conformance test's `PendingOperationIds` shrinks to empty. `ActivityTypeListTests` against
    `habit.yaml`. The log scan (`SensitiveValueScan`) finds no figures next to user IDs.
- **Analytics aggregator (`node --test`):**
  - **Unit:** run maintenance and member-day deltas against `analytics-rules/cases.json`.
  - **Property (SC-003):** random members, habits and day histories in two teams, delivered in 100+
    shuffled orders with repeats, including `StreakUpdated` before its `ActivityLogged`. Final
    member days, runs, best streaks and team buckets equal those computed directly from the final
    statuses. `ANALYTICS_PROPERTY_SEED` reruns one seed.
  - **Integration (DynamoDB Local in `testcontainers`):** both tables in one transaction; every
    event delivered twice (SC-004); concurrent logs by members of one team (bucket conflicts);
    concurrent logs of two habits of one member; a stale change; an invalid event to the
    dead-letter queue; the transaction's item count; and that it publishes nothing.
- **Dispatcher:** the three rules load; `analytics-aggregator` is registered; startup refuses a
  missing queue URL or team table setting for it. Its existing delivery tests run unchanged.
- **Library:** `@stencil/vitest` for `tp-trend-chart` (gaps, withheld bands, the values table,
  states, legend), and the contrast test for the new tokens.
- **App:** Vitest for the filter/URL round trip (range presets and custom dates), the series
  mapping (withheld stays withheld), role navigation, the `/manager` guard, the admin team picker
  and the unavailable and `403` states.
- **Stack (smoke):**
  - **`insights`** (also run by `all`). Each run creates its own team, "Smoke Insights <run>", so its
    buckets start empty and the check can see a bucket go from withheld to shown. It registers four
    members and a manager of that team. Three members create an exercise habit, one also a sleep
    habit. Past days are seeded on the bus, and one member logs today through Tracking. The check
    then expects:
    - that member's own analytics, counts and streak trend, within 10 s;
    - the team's exercise buckets shown, the sleep bucket withheld, and the all-types day equal to
      the exercise figures alone;
    - the manager allowed, refused another team and given `404` for a user path;
    - the fourth member allowed on their own team and refused another;
    - a redelivered seeded event changing nothing;
    - `event_processed` for `analytics-aggregator` under the request's correlation ID in Loki;
    - no habit name or token in Loki.
  - **`insights-load`** (named only) runs R12's load target.
- **Rationale:** the same layers as slices 5 and 6, plus the privacy property this slice's
  clarification calls for.

## R16. Local stack changes

- **`compose.yaml`:**
  - **`insight`:** `AWS_REGION`, `UserDaily__ServiceUrl` and `TeamDaily__ServiceUrl`
    (`http://dynamodb-local:8000`), and `UserDaily__TimeoutMs` and `TeamDaily__TimeoutMs` (`5000`,
    slice 5's R17). No dependency on DynamoDB Local: a missing store gives `503`.
  - **`event-dispatcher`:** the three `ANALYTICS_AGGREGATOR_*` settings (R11). Memory stays at
    192 MB unless the load check's measurement says otherwise (slice 6 measured 54 MiB with two
    functions).
- **Gateway:** `location /api/insights/` exists since slice 2. Both operations are below the prefix,
  so no exact-match location is needed (unlike slice 6's `/api/challenges`).
- **`.env.example`:** `INSIGHTS_LOAD_MEMBERS`.
- **README:** an analytics section (own analytics, team view, the minimum group size and why
  combined figures can look smaller than expected), and the walkthrough's "view analytics" step.
- **No new secrets:** Insight has no database. Its secrets volume (slice 2) keeps carrying only the
  JWT public key configuration.

## R17. System design updates (made in this phase)

- **Section 3.1:** Insight's row and the rules below the table: a query model uses `Application/`,
  `Infrastructure/` and `Api/`, without `Domain/`, and its policy is `TeamAggregatePolicy` (R2).
- **Section 5:** the team aggregates row: buckets of one day and one activity type; withheld below
  3 contributors, including empty buckets; combined figures only from shown buckets.
- **Section 8:** `/analytics` for every role with the team section; `/manager` for managers and
  administrators.
- **D25 (new):** team aggregates are built from fixed daily buckets per activity type, and combined
  figures only from shown buckets (R7), with the alternatives the clarification weighed.
- **No change** to sections 3 (the two tables are already listed), 4.3 (the consumers are already
  listed) or 9.2 (`Read insight-*`; the Lambda's role covers its own tables and queue).

## R18. Implementation findings

Recorded during `/speckit-implement`. None of these changes a design decision or the system design;
each narrows or clarifies a choice above.

- **The aggregator reads the team table's name when an event arrives (T045, R11).**
  `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` is read inside `process`, not at module load, so a
  missing value dead-letters the `ActivityLogged` it concerns instead of stopping the dispatcher,
  which hosts every function. The dispatcher's startup check still refuses a missing dead-letter
  queue URL, as for the other two functions; its test covers that and the registration only.
- **Date messages:** a missing or malformed `from` or `to` gets "Choose a valid date." (R9), and a
  range with an invalid `today` reports only `today`: the other range rules need a valid day to
  compare against.
- **SvelteKit 3:** `goto()` keeps focus and scroll with `reset: false`; `keepFocus` and `noScroll`
  are deprecated. R13 and [contracts/web-routes.md](contracts/web-routes.md) now say so.
- **`/manager` writes `team` first** in the address, then the filters, so a picker change and a
  reload give the same address and no second `goto`.
- **A summary with every bucket withheld** shows "Not enough contributors in this period" in place
  of the figures, and the page shows the all-withheld message in place of the charts.
- **`tp-trend-chart`:** each marker's title names its series ("Exercise, 12 Mar: 67%"), because a
  chart with several series otherwise repeats the same title; in a bar chart a withheld point
  hatches only that series' column; the values table is always in the DOM and toggled with
  `hidden`, so a screen reader finds it the same way every time.
- **Smoke shape checks are hand-written** (`infra/local/smoke/src/insight-client.ts`): the smoke
  image has no YAML parser, and adding one for a check would be the only such dependency. The
  checks mirror `insight.yaml`'s required fields and types, and `ActivityTypeListTests` in Insight
  keeps the activity type list in step with the contract.
- **`insights-load` reads the team as the administrator,** who reads any team (FR-009), instead of
  making one of the members a manager mid-run: a role change needs a fresh sign-in and adds nothing
  to what SC-002 measures.
- **The dispatcher's `local-tables` test** pinned the two shipped tables of slice 6; it now lists
  all four, and expects one TTL attribute per shipped table plus the test's own.
- **Navigation:** the app's `layout.test.ts` pinned the slice 6 menus; it now expects Analytics for
  every role and Team view for managers and administrators.
- **T054, CI:** `.github/workflows/ci.yml` runs `dotnet test` over `TeamPulse.slnx`, which lists
  both Insight projects, and `npm test` over every workspace, which includes
  `@teampulse/analytics-aggregator`. Both jobs already start Testcontainers for slices 5 and 6, so
  nothing changed there.
- **T055, the dispatcher boundary (FR-020):** `git diff main -- infra/local/event-dispatcher`
  touches `Dockerfile`, `package.json`, `src/functions.ts` (one `FUNCTIONS` entry, two lines) and
  three files in `test/`. `delivery.ts`, `put-events.ts`, `routing.ts`, `dead-letters.ts`,
  `server.ts` and the scheduling code are unchanged. Merge points with slice 8, all additions:
  the `FUNCTIONS` map, `contracts/events/routing.json`, the dispatcher's environment in
  `compose.yaml`, `infra/local/elasticmq/elasticmq.conf` and the root `package.json`'s workspaces.
- **Two stacks on one Docker daemon share the build cache.** Slice 8's worktree runs its own
  Compose project (`teampulse-s8`) on the same WSL daemon. After a `docker compose up --build`
  here, `teampulse-notification:local` held slice 8's notification worker (it asked for
  `Queue__Url` and restarted in a loop), although this tree's notification service is the slice 2
  skeleton. `docker compose build --no-cache` gave the right image. While both branches are built
  side by side, rebuild with `--no-cache` before a smoke run, and check that the notification
  service is healthy. The merge removes the problem.
- **The `streaks` smoke check pinned `StreakUpdated`'s matched rules** to `challenge-processor`
  alone. It now expects both rules, sorted, since this slice adds
  `streak-updated-to-analytics-aggregator`.
- **`insights-load` changes while measuring (T051, T057):**
  - **Habits are created one at a time.** Ten members creating habits at once on a fresh database
    made Habit answer `500`: habit creation runs in a serializable transaction (slice 4), and its
    retries on `40001` ran out. That is slice 4's Habit service, unchanged here, and is left for the
    slice that next changes Habit. Only the logging burst is measured.
  - **The first habit gets a 30 s client timeout,** as the logs already had: Habit's first request
    after a fresh start took more than 10 s.
  - **A failed or timed-out read while polling counts as "not shown yet"** instead of rejecting: a
    rejection from the team poll, which runs beside the members' polls, escaped its step and stopped
    the run. The number of such reads is printed.
  - **A warm-up log comes first, unmeasured,** from a member of another team. On a fresh stack the
    first logs meet every component cold, and the first burst took about 14 s at p95 even with 5
    members, while later bursts of three logs took 1.2-1.8 s. SC-001 and SC-002 are about a running
    system.
  - **The seeding step waits up to 3 minutes:** 178 seeded events take every consumer's writes, and
    they were all counted after 77 s. It is setup for SC-008, not a measurement.
- **SC-001 and SC-002 on DynamoDB Local (R12's risk):** with the warm-up, ten members of one team
  logging the same type at once saw their own day after 11.5 s at p50 and 14.5 s at p95, and the
  team bucket 6.6 s after its third log; the later buckets of three logs took 1.2-1.5 s. Every member
  was counted, nothing was dead-lettered, and no read failed. The cause is the hot item R12 named:
  each `ActivityLogged` updates the team's bucket in the same transaction as the member's own items
  (the module's processed-event record must commit with both, D21), so ten transactions on one item
  run one after another on DynamoDB Local, with conflict retries, and the member's own figures wait
  behind the bucket. As R12 decided, the check isn't tuned; slice 9 measures the AWS figure, where a
  transaction takes milliseconds. If AWS misses it too, the fix is to update the bucket in a second
  transaction with its own processed record, which keeps exactly-once counting and frees the
  member's own items from the hot item.
- **The `api` smoke check after a fresh start:** each service builds its OpenAPI document on the
  first request, which took 7.8 s on the busy machine, over the check's 5 s. `api` and
  `correlation` passed when rerun.
- **Load from a whole-solution `dotnet test`:** two timing checks failed once, while every test
  assembly started containers at the same time, and passed on their own:
  - Insight's `An_unreachable_user_store_is_503_within_the_timeout` measured the test host's
    start with the request. The test now starts the host before the stopwatch.
  - Habit's `A_restart_publishes_the_waiting_rows_with_their_original_event_ids` (slice 4,
    unchanged here) saw 1 of 3 rows within its 10 s. It passed on rerun, 143 of 143.
  - Likewise one `npm test` run cancelled the streak processor's redelivery suite when DynamoDB
    Local's port wasn't bound within 60 s; it passed 40 of 40 on rerun.

### Results (T057, T058)

- **.NET:** `dotnet build`, no warnings. `dotnet test`: 851 tests, 849 passed in the full run, and
  the two timing failures above passed on rerun (Insight 91 of 91, Habit 143 of 143).
- **Node:** `npm run build` and `npm run lint` clean. `npm test`: ui-components 165,
  web 286, lambda-shared 26, streak-processor 40, challenge-processor 87, analytics-aggregator 59,
  event-dispatcher 90, all passing (web after the navigation test update, streak-processor on
  rerun).
- **Stack:** `docker compose build --no-cache` (see the build cache finding), then
  `docker compose up -d --wait` on a reset stack: every service healthy; the dispatcher loads 8
  routing rules and creates `insight-user-daily` and `insight-team-daily`.
- **`smoke` (all):** `insights` 16 of 16, `streaks` 11, `challenges` 25, and every other check
  passing; `api` and `correlation` on rerun (see above). Slice 8's stack was running beside this
  one throughout, which is why the machine was busy.
- **`smoke insights-load`** on a reset stack, default 10 members: SC-008 passes (90-day reads at p95
  320 ms for all types and 60 ms for one, team reads 21 ms and 18 ms); SC-001 and SC-002 miss as
  described above. The dispatcher's memory peaked at 64 MiB of its 192 MiB limit, which stays
  (T054).
- **Quickstart (T058),** on a reset stack: steps 1 to 5 as written. The accounts and the logs of
  steps 2.1 and 3.1 were made through the API; the pages were checked in a browser for each role:
  the member's own figures and filters (including the address and a reload), the change to missed,
  the custom range limits, the manager's team view with the withheld types hatched, the employee
  sent from `/manager` to `/analytics`, the one-person team withheld, and the administrator's team
  picker. The API refusals and the empty dead-letter queue matched too. The 10-minute human timing
  of SC-010 wasn't taken, since the setup was scripted. Nothing in quickstart.md needed fixing,
  except that section 6 now mentions the warm-up and points here.
