# Research: Challenges, Leaderboards and Badges

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

The rule from slice 2 still applies: a pin must be a stable release at least two weeks old. Every
library this slice needs is already pinned (R1).

## R1. New pins

- **Decision:** none. Everything this slice uses is already pinned:
  - **.NET:** EF Core 10.0.15 and Npgsql 10.0.3 (Challenge's database, as Habit's),
    `AWSSDK.EventBridge` 4.0.101.12 (the outbox), `AWSSDK.DynamoDBv2` 4.0.110.3 (the progress
    reads), `Testcontainers.PostgreSql` and `Testcontainers.DynamoDb` 4.16.0 (through
    `TeamPulse.BuildingBlocks.Testing`).
  - **Node:** the `@aws-sdk/*` 3.1169.0 clients, `ajv` 8.20.0 with `ajv-formats` 3.0.1 and
    `@opentelemetry/api` 1.10.0 through `@teampulse/lambda-shared`, and `testcontainers` 12.2.1 for
    the processor's integration tests.
  - **App and library:** no new packages. The leaderboard, progress card and badge are plain
    Stencil components; the progress ring already exists.
- **Rationale:** the slice adds a service's first real code, a second Lambda and four components,
  all on the platform slices 2 to 5 built. A new dependency would need a reason this slice doesn't
  have.
- **Alternatives considered:** a charting or table library for the leaderboard. A ranked table of
  at most a few dozen teams is a few lines of markup and tokens.

## R2. The Challenge service's relational model

- **Decision:** the Challenge service gets its domain-model layout (D16) and its own Postgres
  database `challenge` (already created by slice 2's init script, with its `challenge_svc` user and
  secret). Two aggregates, each with its repository ([data model](data-model.md) sections 1 and 2):
  - **`Challenge`:** name, description, activity type, start date, end date, target, creator,
    creation time. Its rules live on the aggregate:
    - `Challenge.Create(...)` checks FR-001 and FR-002 against the administrator's validated
      `today` and throws `DomainException` with a `DomainRule`.
    - `StatusOn(today)` gives `upcoming`, `active` or `ended` (FR-003).
    - `LastDayToJoin` is `EndDate − Target + 1` (FR-005, clarification Q3).
    - `EnsureDeletable(hasParticipants)` refuses a delete once anyone has joined (FR-003,
      clarification Q4).
    - Nothing can change after creation, so there is no update method and no `version` column.
  - **`Enrollment`:** challenge, user, team, join date, join time. `Enrollment.Join(challenge,
    caller, today)` refuses a join after `LastDayToJoin`. It raises `MemberJoined`, which
    `Application/IntegrationEvents` maps to `ChallengeJoined` in the same transaction, through the
    outbox (D10, D20, FR-006).
  - **Uniqueness:** a unique index on `(challenge_id, user_id)`. A second join, from a second tab
    or a retried request, hits it. The handler maps the unique violation to "already joined" and
    answers `200` with the existing enrollment (FR-005).
  - **Delete racing a first join:** the enrollment's foreign key to the challenge uses
    `ON DELETE RESTRICT`. Postgres locks the parent row for the foreign-key check, so the two
    statements serialise:
    - If the delete commits first, the join's insert fails its foreign key. The handler answers
      `404`, as for a challenge that never existed.
    - If the join commits first, the delete fails its foreign key. The handler answers `409`.
    - The handler also checks `EnsureDeletable` before deleting, so the common case never reaches
      the database error. The constraint is the guarantee; the check gives the readable message.
  - **Delete:** `ExecuteDeleteAsync` on the challenge row. No event is published, because no
    `ChallengeJoined` exists for it (clarification Q4).
  - **Outbox:** `AddTeamPulseOutbox<ChallengeDbContext>()` as in Habit and Tracking. Only
    `ChallengeJoined` goes through it.
- **Rationale:** the system design names exactly these two aggregates and their rules (section
  3.1). Letting Postgres enforce "one enrollment per member" and "no delete after a join" removes
  every check-then-act race without a serializable transaction or a lock.
- **Alternatives considered:**
  - **A serializable transaction around "count enrollments, then delete":** works, but needs the
    retry-on-40001 path that slice 5's findings show Habit still trips over under load. The
    foreign key gives the same guarantee with no retry.
  - **Soft delete with a `deleted_at` column:** every query would have to filter it, and a
    deleted challenge has nothing worth keeping.
  - **Enrollment as a child entity of `Challenge`:** loading a challenge would load every
    enrollment, and two members joining at once would conflict on the same aggregate.

## R3. Calendar rules: `today`, status, last day to join, results

- **Decision:** every operation whose answer depends on the date takes the caller's calendar day
  as a required `today` query parameter, validated exactly like slice 5's streak reads: a real
  date within one day of the service's UTC date, otherwise `400` with `errors.today`
  ([data model](data-model.md) section 13).
  - **Status (FR-003):** `upcoming` when `today < startDate`, `active` when
    `startDate ≤ today ≤ endDate`, `ended` when `today > endDate`. Lists filter on it in SQL with
    the same comparisons.
  - **Creating (FR-002):** `startDate ≥ today` (the administrator's), `endDate ≥ startDate`,
    `endDate − startDate + 1 ≤ 90`, `1 ≤ target ≤ endDate − startDate + 1`.
  - **Joining (FR-005, clarification Q3):** allowed while `today ≤ endDate − target + 1`. That one
    rule also refuses every ended challenge, because `target ≥ 1`. The join date stored and
    published is that `today`.
  - **Leaderboard results (FR-018):** `notStarted` before the start date, `live` while active,
    `provisional` from `endDate + 1` to `endDate + 9`, and `final` from `endDate + 10`. Slice 4's
    service accepts days from 8 days before its UTC date, so the end date can still change until
    `endDate + 8` on the service clock, and a member's `today` may be one day ahead of that clock.
    Slice 4's 7-day logging window plus its tolerance at both ends gives `endDate + 10`, so
    "final" is never wrong; the spec's FR-018 states the same dates. The app shows the date
    results become final.
- **Rationale:** one definition of "today", shared with slices 4 and 5, means a member near
  midnight never sees a challenge as active on one page and ended on another. Deriving the join
  date from the same parameter makes FR-008's "join date is the member's own calendar day" exact.
- **Alternatives considered:**
  - **The service's UTC date only:** a member in UTC+10 would see challenges start at 10:00 local
    time and couldn't join on the last allowed day in the evening.
  - **Store a time zone per member:** Identity has no such field, and slices 4 and 5 already
    settled on the device's date.

## R4. Operations

- **Decision:** eight operations in `contracts/openapi/challenge.yaml`, all under
  `/api/challenges`, all requiring a session. Roles are checked by the service on every request
  (FR-001, FR-031).

  | Operation | Who | What |
  |---|---|---|
  | `listChallenges` `GET /api/challenges` | anyone | Paged (`PagedResponse<T>`, D17). Filters `status`, `activityType`, `from`, `to` (overlap), `joined` (the caller's own). Requires `today`. Ordered active first, then upcoming, then ended; within those by start date, then `id` |
  | `createChallenge` `POST /api/challenges` | admin | `201` with the challenge, `400` with field errors, `403` for other roles |
  | `getChallenge` `GET /api/challenges/{challengeId}` | anyone | The challenge with `status`, `lastDayToJoin`, `joined` (the caller's own) and `canJoin` |
  | `deleteChallenge` `DELETE /api/challenges/{challengeId}` | admin | `204`; `409` once anyone has joined; `404` |
  | `joinChallenge` `PUT /api/challenges/{challengeId}/enrollment` | anyone | `201` joined, `200` already joined, `404`, `409` join closed. `PUT`, because joining twice is the same as once |
  | `getMyProgress` `GET /api/challenges/{challengeId}/progress` | anyone | The caller's own counted days and percent, from the progress store |
  | `getLeaderboard` `GET /api/challenges/{challengeId}/leaderboard` | anyone | Team standings with suppression and ranking (R9) |
  | `getMyBadges` `GET /api/challenges/badges` | anyone | The badge catalog with the caller's earned dates (FR-024) |

  - **Privacy (FR-017, FR-020):** no operation takes a user identifier, and no response carries
    one. `joined` and progress are always the caller's. No operation lists who joined.
  - **`getMyProgress` with no data:** a challenge the caller hasn't joined, an unknown challenge
    and a join the processor hasn't handled yet all answer `200` with `countedDays: 0` and
    `percentComplete: 0`, as slice 5's streak reads do. The app knows from `getChallenge` whether
    the caller joined. The answer never depends on anyone else's data.
  - **Store unavailable:** `getMyProgress`, `getLeaderboard` and `getMyBadges` answer `503`
    (`ProgressUnavailable`) when the progress store can't be reached in time (FR-021). The
    relational operations don't touch it.
  - **Team names:** the leaderboard carries `teamId`s only. The app already loads Identity's
    public team list (`GET /api/identity/teams`, slice 3) and shows the names. Challenge never
    calls Identity.
- **Rationale:** the operations map one-to-one onto the spec's user stories, and splitting
  "challenge", "my progress" and "leaderboard" keeps each answer from one store with one rule.
  `/api/challenges/badges` sits beside the challenge routes because badges are Challenge's data
  (system design section 2). The `{challengeId}` route takes only UUIDs, so the literal segment
  can't clash with it.
- **Alternatives considered:**
  - **Embed progress and standings in `getChallenge`:** one call for the page, but the
    relational read would then fail whenever the progress store is down, against FR-029's "mark
    only the affected area".
  - **`POST …/enrollment` returning `409` on a repeat:** the spec asks for a repeat join to
    succeed without change.
  - **A `GET /api/challenges/progress` list for the dashboard:** the dashboard shows the
    member's active joined challenges, a handful at most. `listChallenges?joined=true&status=active`
    plus one progress and one leaderboard read each is enough.

## R5. The progress store: one table, `challenge-progress`

- **Decision:** all of Challenge's high-throughput data lives in **one** DynamoDB table,
  `challenge-progress`, keys `pk` and `sk`, TTL attribute `expiresAt`, like `tracking-streaks`.
  Six item kinds ([data model](data-model.md) sections 4 to 9):

  | Item | `pk` | `sk` |
  |---|---|---|
  | Member lock | `USER#<userId>` | `MEMBER` |
  | Day status | `USER#<userId>` | `DAY#<activityType>#<YYYY-MM-DD>#<habitId>` |
  | Member progress (with the enrollment copy, D14) | `USER#<userId>` | `PROGRESS#<challengeId>` |
  | Badge award | `USER#<userId>` | `BADGE#<badgeId>` |
  | Team standing | `CHALLENGE#<challengeId>` | `TEAM#<teamId>` |
  | Processed-event record | `PROCESSED#challenge-processor#<eventId>` | `PROCESSED` |

  - **Reads by the service:** one `GetItem` for the caller's progress (`USER#<sub>`,
    `PROGRESS#<challengeId>`), one `Query` for the caller's badges (`USER#<sub>`, prefix
    `BADGE#`), one `Query` for a leaderboard (`CHALLENGE#<challengeId>`, prefix `TEAM#`). Member
    keys come from the token's `sub` only.
  - **The system design changes (D23):** section 3 lists three tables
    (`challenge-enrollments`, `challenge-progress`, `challenge-badges`). This slice uses one and
    records why in the decision log before any code. Section 3, the IAM row in section 9.2 and
    D14's wording are updated in this phase.
- **Rationale:**
  - **The consumer module works with one table per consumer.** Slice 5's `createConsumer` gives
    `process` one `tableName` and writes the processed-event record there, so the record commits in
    the same transaction as the change (D21). Three tables would mean changing that contract and
    a transaction across tables for no gain.
  - **Free tier:** provisioned DynamoDB capacity in AWS is counted across tables. One table at low
    capacity leaves room for Insight's and Notification's tables in slices 7 and 8.
  - **One partition per member:** the processor reads a member's enrollments, recent days and
    badges with prefix queries on one key, and the member lock (R6) sits next to them.
  - **The same shape as `tracking-streaks`:** one bootstrap entry in `tables.json`, and one CDK
    construct pattern in slice 9.
- **Alternatives considered:**
  - **The three tables as listed:** needs a multi-table consumer context, three bootstrap entries,
    three sets of IAM statements and three capacity allocations, for data that is always read and
    written together.
  - **Enrollments read from Postgres by the Lambda:** rejected by D14 (VPC placement and paid
    interface endpoints).

## R6. Processing the four events

- **Decision:** `challenge-processor` (in Challenge's boundary, D9) accepts `ChallengeJoined`,
  `ActivityLogged`, `StreakUpdated` and `HabitCompleted` (FR-014), and publishes
  `ChallengeProgressUpdated` and `BadgeAwarded`. All writes go through the shared module's
  transaction (R12).
  - **One read per event:** `process` starts with a consistent `Query` of the whole member
    partition (`pk = USER#<userId>`): the lock, the recent day statuses, the progress items and
    the badges, a few dozen small items. Team standings are read by key as needed.
  - **Member lock (every event that touches progress):** `process` reads the member lock item and
    writes it back with `version + 1`, conditioned on the version it read. So a member's
    `ChallengeJoined` and `ActivityLogged` events serialise: one commits, and the other is cancelled
    and re-run on fresh reads by the module's conflict retry. Without it, a join could read the
    days before a concurrent log wrote its day, while the log read the enrollments before the join
    created one, and that day would be lost.
  - **`ActivityLogged` (`userId`, `teamId`, `habitId`, `activityType`, `status`, `activityDate`):**
    1. Read the day status item for that habit and day. If the incoming change is older (envelope
       `occurredAt`, then `eventId`, exactly as slice 5's R7), the outcome is `stale` and nothing
       is written.
    2. Query the member's day items for that activity type and date (prefix
       `DAY#<activityType>#<date>#`). Work out whether the day was "done" before and after the
       change: done means at least one habit of that type is `done` that day (FR-008).
    3. Write the day item with `expiresAt` (R7's retention).
    4. If the day's done-ness changed, query the member's progress items (prefix `PROGRESS#`).
       For each one with the same activity type whose counting window contains the date (R7), add
       the date to or remove it from `countedDates`, and update its team standing (R7, R14).
    5. If the status is `done` and the member doesn't hold `first-step`, award it (R8). If a
       progress item reaches its target and the member doesn't hold `challenge-finisher`, award it.
  - **`ChallengeJoined` (`challengeId`, `userId`, `teamId`, `activityType`, `startDate`,
    `endDate`, `target`, `joinedOn`):**
    1. If the progress item exists, nothing changes (`unchanged`).
    2. Query the member's day items for that activity type. Every date inside the counting window
       on which a habit is done goes into `countedDates`. This is how a join-day entry logged
       before joining still counts (FR-008, clarification Q2).
    3. Create the progress item, and add the member to the team standing: `participants + 1`,
       plus their counted days.
    4. Award `challenge-finisher` if the counted days already reach the target.
  - **`StreakUpdated` (`userId`, `longestStreak`):** award each `longestStreakAtLeast` badge whose
    threshold `longestStreak` reaches, unless already held (R8). No member lock: badge awards are
    conditioned on the badge not existing.
  - **`HabitCompleted` (`userId`):** award `goal-achieved` unless already held.
  - **Badge writes:** `Put` with `attribute_not_exists(pk)`. Two events awarding the same badge at
    once: one commits, the other is cancelled, re-runs, finds the badge and awards nothing.
  - **Events:** one `ChallengeProgressUpdated` per team standing that changed, and one
    `BadgeAwarded` per badge awarded (FR-011, FR-023).
  - **Transaction size:** a `TransactWriteItems` holds at most 100 items. One `ActivityLogged`
    writes the lock, the day, two items per matching challenge, up to two badges and the processed
    record, so a member can be in 47 overlapping challenges of one activity type before the limit.
    Beyond that the handler throws and the event is dead-lettered, where the operator sees it.
    Administrators create a handful of challenges at a time, so this is documented, not designed
    around.
- **Rationale:** each event's work reads and writes only the member's partition and the
  standings of challenges they joined. The member lock and the version-checked standings make
  concurrent events safe without serialising unrelated members.
- **Alternatives considered:**
  - **Counters only (`ADD countedDays :1`) per `ActivityLogged`:** order-dependent, double-counts a
    day when two habits of the type are done, and can't undo a correction.
  - **Reserved concurrency of 1 for the function:** serialises every member's events, and the local
    dispatcher runs deliveries in parallel anyway.

## R7. Scoring rules and the shared cases

- **Decision:** the scoring rules are written once, in
  `backend/services/challenge/scoring-rules/README.md`, with
  `backend/services/challenge/scoring-rules/cases.json`, like slice 5's streak rules. The processor
  implements them (`challenge-processor/src/scoring.ts`) and is tested against every case. The
  service reads stored results and never recomputes them.
  - **Counting window:** from `max(joinedOn, startDate)` to `endDate`, both inclusive.
  - **Counted day:** a date in the window on which at least one of the member's habits of the
    challenge's activity type is `done`, as the day statuses currently stand.
  - **Member progress:** `countedDays = |countedDates|`. `percentComplete =
    floor(100 × min(countedDays, target) / target)`.
  - **Team standing:** `participants`; `score = Σ countedDays`; `cappedDays =
    Σ min(countedDays, target)`; `percentComplete = floor(100 × cappedDays / (participants ×
    target))` (FR-009, clarification Q1). Whole percentages only, so "equal" in ranking (R9) is
    what the reader sees.
  - **Updating a standing:** from the member's old and new `countedDays`: `score += new − old`,
    `cappedDays += min(new, target) − min(old, target)`, and `participants + 1` on a join. The
    standing item carries `version` and is written conditioned on the version read (R14).
  - **Day status retention (clarification Q2):** a day item gets `expiresAt` = its date + 10 days.
    Slice 4 accepts a day until 8 days after it on the service clock. A day item is needed only
    while its day can still change, or while a join can still count it, and a join counts only
    its own `today`. 10 days covers both with margin. After that, `countedDates` on each progress
    item is the only record, and that day can't change any more.
  - **Cases:** each case has the member's day statuses (`date`, `habitId`, `status`), the
    enrollment (`joinedOn`, `startDate`, `endDate`, `target`) and the expected `countedDates`,
    `countedDays` and `percentComplete`. There are also team cases: several members' counts and
    the expected `score`, `cappedDays` and `percentComplete`. Every spec edge case has one: two
    habits done on one day, a correction to missed with another habit still done, days before
    joining, a join-day entry logged before joining, overshooting the target, joining an upcoming
    challenge, and late logging after the end.
- **Rationale:** the processor is the only place that counts, so one implementation tested
  against one case file is enough. The service only ranks and suppresses (R9), which needs no
  counting.
- **Alternatives considered:**
  - **Recount every progress item from day statuses on each change:** needs every day of the
    challenge kept, up to 90 days for every member, including members who never join. Keeping
    `countedDates` on the progress item needs only 10 days of statuses.
  - **A shared C# implementation:** the service never counts, so there is nothing to share.

## R8. Badges

- **Decision:** the catalog and its rules are one static file,
  `backend/services/challenge/badge-rules/badges.json`, with `README.md` (the rule kinds) and
  `cases.json` next to it (FR-022, system design section 2).
  - **Catalog entry:** `id` (a slug, the only thing events carry), `name`, `description` (what it
    asks for), `rule`: `{ "kind": "firstDoneDay" }`, `{ "kind": "longestStreakAtLeast", "days":
    7 }`, `{ "kind": "habitCompleted" }` or `{ "kind": "challengeTargetReached" }`. The order in
    the file is the display order.
  - **The five badges (FR-022):** `first-step`, `one-week-strong` (7), `thirty-day-habit` (30),
    `goal-achieved`, `challenge-finisher`.
  - **Who reads it:**
    - **The processor** imports the JSON (`with { type: 'json' }`) and evaluates each rule kind in
      `challenge-processor/src/badges.ts`. A kind it doesn't know fails its tests.
    - **The service** embeds the same file as a resource and serves `id`, `name` and
      `description` in `getMyBadges`. Its unit test checks that every kind is one the processor
      knows (the kind list is in the README) and that ids are unique slugs.
  - **Awarding (FR-023):** at most once per member per badge, when the threshold is reached or
    passed (`longestStreak ≥ days`), never withdrawn. The badge item records `awardedOn` (the
    event's date: `activityDate` for logged days, the `occurredAt` date otherwise) and the
    `eventId` that awarded it.
  - **Cases:** each case is a sequence of events for one member (`ActivityLogged` done or missed,
    `StreakUpdated` with values, `HabitCompleted`, a challenge reaching its target), with the
    expected badges after each step. They include a jump from 5 to 9, a repeat, and a correction
    after an award.
- **Rationale:** the system design asks for static rules shared by the API and the Lambda. The
  display text lives only in the file, so `BadgeAwarded` carries a slug and no text (FR-032).
  Adding a badge of an existing kind is a data change.
- **Alternatives considered:**
  - **Badges in Postgres, editable by administrators:** not asked for, and the Lambda can't read
    Postgres (D14).
  - **A rule expression language:** five badges of four kinds don't need one.

## R9. The leaderboard

- **Decision:** the service builds the leaderboard from the challenge's team standings and its
  own domain policy, `Domain/Leaderboards/Leaderboard` (FR-015, FR-016, FR-018):
  - **Suppression:** a standing with `participants < 3` becomes
    `{ teamId, ranked: false }` with `rank`, `percentComplete`, `score` and `participants` all
    `null`, for every caller, including that team's members. The threshold is a named constant,
    `MinimumGroupSize = 3`, the system design's k (section 13, Q7).
  - **Ranking:** ranked teams by `percentComplete` descending, competition ranking: equal values
    share a rank and the next rank skips (1, 1, 3). Then by `teamId`, for a stable order. Unranked
    teams follow, ordered by `teamId`.
  - **Results:** `notStarted`, `live`, `provisional` or `final` (R3), and `finalOn` (`endDate + 10`).
  - **Empty:** a challenge with no standings returns an empty `teams` list (the spec's empty
    state).
  - **Unknown challenge:** `404`. Challenges are public, so existence is no secret.
  - **No identities:** a standing has no member list, and the response schema allows no user
    fields (`additionalProperties: false`).
- **Rationale:** suppression happens in the one service that owns the data, on every request
  (constitution Principle I, FR-016). Keeping it in a pure domain class makes it a plain unit test,
  including the boundary at 2 and 3 participants (SC-006).
- **Alternatives considered:**
  - **The processor writes suppressed standings:** the processor would then decide what readers
    see, and the threshold would live in Node and C#.
  - **Dense ranking (1, 1, 2):** both are common; competition ranking says honestly that two
    teams are ahead.

## R10. Events and the catalog changes

- **Decision:** three new schemas in `contracts/events/`, each `schemaVersion` 1 with
  `additionalProperties: false` (FR-030):
  - **`ChallengeJoined`** (`teampulse.challenge`, Challenge's outbox): `challengeId`, `userId`,
    `teamId`, `activityType`, `startDate`, `endDate`, `target`, **`joinedOn`**.
  - **`ChallengeProgressUpdated`** (`teampulse.challenge`, `challenge-processor`): `challengeId`,
    `teamId`, `score`, `percentComplete`, **`participants`**.
  - **`BadgeAwarded`** (`teampulse.challenge`, `challenge-processor`): `userId`, `badgeId`.
  - **Catalog changes (system design section 4.3, updated in this phase):**
    - `ChallengeJoined` gains `joinedOn`: the processor can't apply FR-008's counting window
      without it.
    - `ChallengeProgressUpdated` gains `participants`: Notification (slice 8) must apply the
      minimum group size before it says anything about a team's standing (spec Assumptions), and
      it can't do that without the count. `score` is the team's total counted days.
  - **No free text (FR-032):** no challenge name or description, no habit name, no badge name.
    `badgeId` is a slug.
  - **Activity type list:** `ChallengeJoined.activityType` is a copy of habit.yaml's
    `ActivityType`, checked by a test, like `ActivityLogged`'s.
  - **Correlation (FR-033):** `ChallengeJoined` carries the join request's correlation ID. The
    processor's events carry the incoming event's, through the shared module.
- **Rationale:** the catalog already names these three events. The two added fields are the
  minimum the consumers need; each is a non-sensitive categorical value.
- **Alternatives considered:**
  - **The processor derives `joinedOn` from `occurredAt`:** `occurredAt` is UTC time, and the join
    date is the member's calendar day (R3). Near midnight they differ.
  - **`ChallengeProgressUpdated` per member:** a per-person progress event would put individual
    progress on the bus, which Notification doesn't need for team messages.

## R11. Routing and the dispatcher

- **Decision:**
  - **`routing.json` gains four rules,** one per accepted event type, each targeting
    `challenge-processor`: `challenge-joined-to-challenge-processor`,
    `activity-logged-to-challenge-processor`, `streak-updated-to-challenge-processor` and
    `habit-completed-to-challenge-processor`. Slice 5's
    `activity-logged-to-streak-processor` stays unchanged (FR-014). Each rule has one target,
    because routing matches on `source` and `detail-type` only and EventBridge allows several
    rules per event.
  - **When the rules land:** the event schemas and `challenge.yaml` are committed in this phase
    (Principle III). The routing rules are added in the same task that registers
    `challenge-processor` in the dispatcher. The dispatcher refuses to start, and its tests fail,
    when a routing target has no registered handler, so committing the rules earlier would break
    the stack on this branch.
  - **Dispatcher:** `src/functions.ts` registers `challenge-processor`. The image copies the new
    workspace and `backend/services/challenge/badge-rules/`, which the processor imports.
    `tables.json` gains `challenge-progress`. `elasticmq.conf` gains `challenge-processor-dlq`.
    Compose gains `CHALLENGE_PROCESSOR_TABLE_NAME` and `CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL`.
  - **The `dispatcher` smoke check:** its sample sends `HabitCompleted` with a placeholder
    envelope. That type is now routed, and the placeholder `data` would be dead-lettered as
    `InvalidEvent` on every smoke run. The sample changes to `HabitArchived`, which stays unrouted
    until slice 8.
  - **Still unrouted after this slice:** `HabitCreated`, `HabitArchived`,
    `ChallengeProgressUpdated` and `BadgeAwarded`. Their consumers arrive in slices 7 and 8.
- **Rationale:** one rule per event type is the existing pattern, and the same file feeds the CDK
  in slice 9.
- **Alternatives considered:** one rule with two targets for `ActivityLogged`. Valid in
  EventBridge, but the rule's name would describe two consumers, and adding the analytics
  aggregator in slice 7 would change an existing rule instead of adding one.

## R12. A change to the shared consumer module: empty results commit nothing

- **Decision:** when `process` returns no writes and no events, the module commits nothing: no
  processed-event record, no transaction. It logs `event_processed` with the returned outcome.
  `ProcessingOutcome` gains `unchanged` for "valid, current, and nothing to do".
  - **Why it is still idempotent:** a redelivery runs `process` again on the current state. An
    event that changed nothing then (stale, already-held badge, a log of an activity type nobody
    is enrolled in for a member who already has `first-step`) changes nothing again. State only
    moves forward: day statuses by `occurredAt`, badges once.
  - **Who benefits:** `StreakUpdated` and `HabitCompleted` events that award nothing (most of
    them), and stale `ActivityLogged` deliveries in both processors.
  - **Contract:** this slice's [consumer-module changes](contracts/consumer-module.md) amend slice
    5's contract. Slice 5's tests for stale events change from "a record is written" to "nothing
    is written".
- **Rationale:** after this slice, every logged day reaches two consumers, and most `StreakUpdated`
  deliveries award no badge. A processed-event record for each would add a DynamoDB write per
  event, against DynamoDB Local's ceiling of about 8 transactions a second (slice 5's R17) and
  against provisioned capacity in AWS.
- **Alternatives considered:**
  - **Keep writing a record for every event:** correct, but roughly 30% more writes on the
    load path for no protection.
  - **Skip the record only in `challenge-processor`:** the same reasoning holds for both
    consumers, and the module is the one place repeat detection lives.

## R13. DynamoDB plumbing for .NET services: `TeamPulse.BuildingBlocks.DynamoDb`

- **Decision:** a third shared library, `backend/building-blocks/TeamPulse.BuildingBlocks.DynamoDb`,
  holds what Tracking wrote for its streak reads and Challenge now needs too:
  - the store options (table name, `ServiceUrl`, region, timeout) and their validator, bound from
    a section the service names (`Streaks` for Tracking, `Progress` for Challenge);
  - the client factory: placeholder credentials when `ServiceUrl` is set, otherwise the default
    chain (slice 5's R9);
  - the background warm-up read (slice 5's R17);
  - the classification of SDK failures into "store unavailable" kinds (`timeout`, `unreachable`,
    `missing_table`, `error`) that handlers map to `503`.

  Tracking moves onto it with no change to its settings or behaviour. Its tests stay green.
  `AddTeamPulseDynamoStore<TMarker>(sectionName)` registers one keyed store per section. The
  system design gets **D24** and updates sections 7 and 10 in this phase.
- **Rationale:** CLAUDE.md's rule is to move code into a library when a second service needs it.
  Slices 7 and 8 bring Insight and Notification, which use DynamoDB but not Postgres. Putting it in
  `TeamPulse.BuildingBlocks` would drag `AWSSDK.DynamoDBv2` into Identity and Habit. Putting it in
  `TeamPulse.BuildingBlocks.Persistence` would drag EF Core into Insight, which D18 rejected.
- **Alternatives considered:**
  - **Copy Tracking's five files into Challenge:** two copies of security-relevant credential
    handling, and four by slice 8.
  - **Wait for slice 7:** the copy would exist for one slice and then be removed.

## R14. Throughput and contention on the local platform

- **Decision:**
  - **Writes per logged day (enrolled member):** `streak-processor` 1–2 (transaction, plus marking
    `StreakUpdated` sent), `challenge-processor` 2 (transaction, plus marking
    `ChallengeProgressUpdated` sent), and `StreakUpdated` → `challenge-processor` 0 unless a badge
    is awarded (R12). About 4 writes a day logged, against DynamoDB Local's 8–16 a second (slice
    5's R17).
  - **The hot item:** every enrolled member of a team updates that team's standing. Concurrent
    updates conflict on its `version`. The module re-runs `process` up to 3 times with jitter, then
    the dispatcher retries after 2 s and 4 s. A standing only conflicts with members of the same
    team in the same challenge.
  - **Local load target:** `challenges-load` uses 10 members in 2 teams, like `streaks-load`'s 10,
    and measures own progress visible within 5 s at p95 (SC-001) and every
    `ChallengeProgressUpdated` within 10 s of its `ActivityLogged`. `CHALLENGES_LOAD_MEMBERS`
    changes the count. The AWS figure is set in slice 9.
  - **Logged days of members in no challenge:** 1 write (the lock and the day item in one
    transaction). The day item is needed for FR-008's join-day rule.
- **Rationale:** exact `ChallengeProgressUpdated` values need a read-modify-write of the standing;
  version checks make that safe and only cost retries when one team's members log at the same
  instant.
- **Alternatives considered:**
  - **No standing item; the leaderboard sums member items at read time:** no hot item, but the
    processor would have to sum a team's members to publish `ChallengeProgressUpdated`, from a
    read that misses concurrent changes, so the event's values could be stale or repeated. That
    breaks FR-011's "exactly one event with the new values".
  - **Sharded standing counters:** the standard fix for hot counters at high write rates. Ten
    members a second per team doesn't need it.

## R15. The app

- **Decision:**
  - **Routes** ([contracts/web-routes.md](contracts/web-routes.md)): `/challenges` (list with
    filters), `/challenges/[challengeId]` (details, join, own progress, leaderboard),
    `/challenges/badges` (the collection), `/admin/challenges` (create, list, delete; inside the
    existing administrator guard). The dashboard gains a "Challenges" section. Navigation gains
    "Challenges" for every role, and the admin page links to `/admin/challenges`.
  - **Filters (FR-025):** `status`, `activityType`, `from`, `to` as `$state` mirrored into the URL
    with slice 4's `#lib/url-filters.ts` and `goto(…, { replace: true, keepFocus: true, noScroll:
    true })`. Each change re-reads the list with a 250 ms debounce, and stale responses are
    dropped. The default filter is `active` and `upcoming`.
  - **Watching (FR-027):** `#lib/challenges.ts` provides `watchProgress(challengeId, previous,
    today, { signal })`, which re-reads `getMyProgress` once a second for up to 10 seconds, as
    `watchStreak` does. It starts after a join, and on the dashboard after a log of a habit whose
    activity type matches an active joined challenge. The leaderboard is re-read once when the
    watch sees a change.
  - **Components (FR-028, [contracts/ui-components.md](contracts/ui-components.md)):**
    - `tp-leaderboard` (new): a semantic table of standings, with a caption and an own-team
      highlight. Unranked rows say "Not enough participants yet". It handles the empty and
      unavailable states.
    - `tp-progress-card` (new): a heading, a `tp-progress-ring`, a value line ("4 of 15 days") and
      a detail line, with loading and unavailable states.
    - `tp-badge` (new): earned or not earned, the name, what it asks for, and the date earned.
    - `tp-progress-ring` (existing): unchanged.
    - New tokens: `--tp-color-leaderboard-own-team`, `--tp-color-badge-earned` and
      `--tp-color-badge-locked`, covered by the contrast test.
  - **Unavailable (FR-029):** a `503` or network failure on progress, leaderboard or badges marks
    only that component unavailable.
  - **Generated types:** `generate` adds `contracts/openapi/challenge.yaml` →
    `src/lib/api/generated/challenge.d.ts`.
- **Rationale:** the same patterns as slices 4 and 5 (URL-mirrored filters, a short watch instead
  of push) keep the app consistent and need no new infrastructure.
- **Alternatives considered:**
  - **Server-sent events for live leaderboards:** rejected in slice 5 for streaks, for the same
    reasons (CloudFront, the ALB and the static build).
  - **A leaderboard rendered in the app, not the library:** the constitution names leaderboard
    tables as library components.

## R16. Testing

- **Challenge service (.NET, xUnit v3):**
  - **Unit:** `Challenge` (creation rules, status, last day to join, delete rule), `Enrollment.Join`,
    the `Leaderboard` policy (suppression at 2 and 3 participants, competition ranking, results
    states), the field rules, and the badge catalog file (unique slugs, known kinds).
  - **Integration:** `WebApplicationFactory` with `PostgresContainerFixture` and
    `DynamoDbContainerFixture`, standings and progress seeded in the data model's item formats.
    They cover every operation and its validation, a repeat join, the delete/join race (both
    orders, run concurrently many times), the outbox writing `ChallengeJoined` in the join's
    transaction, `503` with the store stopped, and endpoint enumeration (every operation needs a
    session; create and delete need the admin role).
  - **Privacy matrix (FR-031, SC-005, SC-006):** employee, manager and administrator tokens
    against every operation. No response carries another user's ID or progress. A team below 3
    participants is suppressed for every role. Members and managers can't create or delete.
  - **Contract tests:** every operation's responses against `challenge.yaml`, and every published
    `ChallengeJoined` against its schema (`EventAssertions`). The log scan (`SensitiveValueScan`)
    looks for challenge names and descriptions.
- **Shared consumer module:** the empty-result change (R12): nothing is written, `event_processed`
  is logged, and a redelivery is still correct. Slice 5's streak processor tests are adjusted for
  stale events.
- **Challenge processor (`node --test`):**
  - **Unit:** `scoring.ts` against `scoring-rules/cases.json`, `badges.ts` against
    `badge-rules/cases.json`, and the catalog's kinds.
  - **Property (SC-003):** random members, enrollments and day histories, delivered in 100+
    shuffled orders with repeats. Final progress, standings and badges equal those computed
    directly from the final statuses. `CHALLENGE_PROPERTY_SEED` reruns one seed.
  - **Integration (DynamoDB Local in `testcontainers`):** a join after a same-day log, a log after
    a join, concurrent logs by members of one team (standing conflicts), a crash before publish
    (republished with the same `eventId`), every event delivered twice (SC-004), the transaction
    item count, and every published envelope against its schema (FR-030).
- **Dispatcher:** the four new rules load. `challenge-processor` is registered. Startup refuses a
  missing dead-letter queue URL for it.
- **App:** Vitest for the filter/URL round trip, `watchProgress`, the join flow, the admin form's
  field errors, the delete refusal, and the unavailable states. `@stencil/vitest` for the three
  components. The contrast test for the new tokens.
- **Stack (smoke):**
  - **`challenges`** (also run by `all`) creates two teams and four members, three in one team.
    The administrator creates an exercise challenge starting today with target 1. The members
    join, and one logs today as done through Tracking. The check then expects:
    - that member's progress at 1 of 1, and their team at 33% with 3 participants;
    - the one-member team unranked and suppressed;
    - `ChallengeJoined` and `ChallengeProgressUpdated` under the request's correlation ID;
    - `first-step` and `challenge-finisher` in the member's badges, and `one-week-strong` after
      six earlier days are seeded on the bus and today is logged;
    - a challenge with a participant can't be deleted, and an empty one can;
    - no challenge name, habit name or token in Loki.
  - **`challenges-load`** (named only) runs R14's load target.
- **Rationale:** the same layers as slice 5, plus the race and suppression tests this slice's
  rules call for.

## R17. Local stack changes

- **`compose.yaml`:**
  - **`challenge`:** `Database__*` (as Habit's), `Events__ServiceUrl` and `AWS_REGION` for the
    outbox, `Progress__ServiceUrl: http://dynamodb-local:8000` and `Progress__TimeoutMs: 5000`
    (slice 5's R17). It `depends_on` `postgres` and `secrets-init`, as Habit does. There is no
    dependency on DynamoDB Local: a missing store gives `503`.
  - **`event-dispatcher`:** `CHALLENGE_PROCESSOR_TABLE_NAME: challenge-progress` and
    `CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL`. Memory stays at 192 MB unless measurement says
    otherwise. The second function shares the AWS clients' code, but each handler holds its own
    clients.
  - **`smoke`:** no change. It already mounts its secrets and reaches the gateway and the
    dispatcher.
- **`.env.example`:** documents `CHALLENGES_LOAD_MEMBERS`.
- **README:** a challenges section (create, join, leaderboard, badges), the walkthrough steps, and
  the leaderboard's minimum group size.
- **No new secrets:** `challenge_svc`'s password has been generated by `secrets-init` since slice 2.

## R18. System design updates (made in this phase)

- **D23:** Challenge's high-throughput data in one table, `challenge-progress` (R5). Section 3's
  table row and IAM row in section 9.2 change accordingly.
- **D24:** `TeamPulse.BuildingBlocks.DynamoDb` (R13). Sections 7 and 10.
- **Section 4.3:** `ChallengeJoined` gains `joinedOn`. `ChallengeProgressUpdated` gains
  `participants`, and `score` is defined as total counted days (R10). The consumer module's empty
  result (R12).
- **Section 5:** the leaderboard row reads "every signed-in user; team-level only; teams with fewer
  than 3 participants suppressed".
- **Section 8:** the challenge routes.
- **D14:** its trade-off note ("an activity logged in the same instant as joining can be missed")
  no longer holds. The processor keeps recent day statuses and a member lock (R6), so the note is
  replaced.

## R19. Implementation findings

Recorded during `/speckit-implement` (tasks T056, T085, T087). None changes a system design decision.

- **Root namespace `TeamPulse.Challenges`:** a `TeamPulse.Challenge` root namespace hides the
  `Challenge` aggregate type, exactly as `TeamPulse.Habit` hid `Habit`. The service and its tests use
  `TeamPulse.Challenges` and `TeamPulse.Challenges.Tests`; the assemblies keep their names
  (`TeamPulse.Challenge.Api`). CLAUDE.md records it.
- **Postgres reports a `RESTRICT` refusal as SQLSTATE 23001, not 23503.** A delete refused by the
  enrollments' `ON DELETE RESTRICT` foreign key raises `restrict_violation` (23001); an insert whose
  challenge is gone raises `foreign_key_violation` (23503). The join/delete race test found it (the
  delete answered `500`). `IsForeignKeyViolation()` in `TeamPulse.BuildingBlocks.Persistence` accepts
  both. Over 50 concurrent runs, every run ends with exactly one success (R2 holds).
- **The gateway needed an exact match for `/api/challenges`,** as for `/api/habits`: the list and
  create are the prefix itself, and `location /api/challenges/` alone answers them with a 301.
- **Content-type matching runs before authorization for a body-less POST:** an anonymous `POST
  /api/challenges` with no body is a `404`, not a `401`. With the JSON body every client sends, it is
  `401`. Habit's create behaves the same; the enumeration test sends a body.
- **.NET OTLP log entries carry no `eventName` attribute** in Loki (the Node consumers' do). The smoke
  check finds `challenge_joined` by its message under the join's correlation ID.
- **`ProcessResult.committed` (consumer module):** an optional callback the module runs once after
  the attempt that commits, never for an empty result. `standing_updated` and `badge_awarded` are
  logged there, so a conflict retry never logs a change twice. [contracts/consumer-module.md](contracts/consumer-module.md)
  documents it.
- **`first-step` is awarded for a stale done event too:** done@t1 followed by missed@t2, delivered in
  reverse order, makes the done event stale, yet the member did mark a habit as done. Without this
  the badge would depend on delivery order (SC-003). The badge-rules README states it.
- **`challenge-finisher` depends on delivery order, by design:** it is never withdrawn (FR-023), so a
  transient reach that a later correction undoes keeps the badge in one order and never awards it in
  another. The property test checks that it is held whenever the final count reaches a target, and
  never held when the days ever done couldn't reach one. The other four badges are order-independent
  and checked exactly.
- **`reachedTargetOn`** is the `target`-th counted day in date order at the moment the target is
  first reached; it is set once and is the finisher's `awardedOn` on both the join and the log path.
- **A newer change with the same status still rewrites the day item** (and takes the member lock), so
  the stored `changedAt` stays right for later out-of-order events.
- **Transaction size:** the worst case for one `ActivityLogged` is a new member's first done day in
  `n` overlapping target-1 challenges of one type: the lock, the day, two items per challenge, two
  badges and the processed record. `n = 47` (99 items) commits; `n = 48` (101 items) is rejected by
  DynamoDB with `ValidationException`, so the event is retried and dead-lettered, as R6 documents.
- **Concurrency:** three teammates logging at once produce `consumer_conflict_retry` and end with the
  exact standing. A member's join and log at the same instant never lose the day (25 runs).
- **`watchProgress` takes no `today`:** `getMyProgress` has no `today` parameter, so data-model.md
  section 18 now matches contracts/web-routes.md.
- **The leaderboard component's `results` prop** clashes with an old HTML attribute of the same name
  in Stencil's and Svelte's typings (a number). It works at run time; `svelte-elements.d.ts` omits the
  built-in attribute for `tp-leaderboard`.
- **`ChallengePage`** is the shared `PagedResponse<T>` (D17), not a separate response record.
- **Load (T082, fresh stack, 10 members in two teams, target 5):** own progress visible at p50 2.9 s,
  p95 3.9 s (SC-001, under 5 s); `first-step` visible at p95 3.9 s (SC-002); every
  `ChallengeProgressUpdated` within 3.0 s of its `ActivityLogged` (under 10 s); with 100 challenges,
  the list at p95 52 ms (SC-008, under 1 s).
- **Memory (T085):** under `challenges-load` the dispatcher, hosting both functions, stayed at about
  54 MiB of its 192 MiB limit, so the limit is unchanged. Challenge used about 107 MiB of 192 MiB,
  Tracking about 92 MiB.
- **CI (T085):** `.github/workflows/ci.yml` needs no change: its solution-level `dotnet test` runs
  Challenge's container tests, and the root `npm test` runs `@teampulse/challenge-processor`.
- **Every check (T087), 2026-12-03:** `npm run build` and `npm run lint` clean; `dotnet build` with 0
  warnings and 0 errors; no pending model changes for Challenge; `npm test` 605 passed (ui-components
  119, web 244, lambda-shared 26, streak-processor 40, challenge-processor 87, event-dispatcher 89).
  `dotnet test` 763 of 766 in the full parallel run: one Challenge test waited for any
  `ChallengeJoined` on the shared bus instead of its own (fixed), and two badge reads hit the 10 s
  progress-store timeout while every test assembly's containers started at once on a busy machine
  (the cold first SDK call, as Tracking's factory notes). Rerun on its own, Challenge passed 94 of 94.
  On the stack: `smoke all` passed (the `challenges` check's 25 steps included), and
  `challenges-load` passed on a freshly reset stack.
- **Quickstart on a fresh installation (T088):** sections 1 to 7 behave as written. In a browser on a
  freshly reset stack: an administrator created teams and "January Move" (the 31-day target was
  refused under its field), a new member filtered the list (the address followed), joined ("You're
  taking part"), followed "Create an exercise habit" (the type preselected), marked the habit done on
  the dashboard, and the Challenges card changed to "1 of 2 days" within about 7 s without a reload;
  the leaderboard listed the member's team as "Not enough participants yet", and **First step** was
  earned. About 6 minutes of active steps (SC-009). On this machine, after hours of container test
  runs, the Docker daemon in WSL slowed every service to 20–60 s responses; restarting it fixed that.
  It wasn't related to this slice (Identity and Habit were equally slow).
- **Read skew in both processors (found by CI on PR #5):** `streak-processor` queried a habit's day
  items and then read its streak item, whose version guards the write. A change committed between
  the two reads passed the version check with days that missed it, so 20 concurrent deliveries
  could end at a streak of 8/11 instead of 20/20 (slice 5's "concurrent deliveries" test, rarely).
  The fix is to read the versioned item first: any later change bumps it and fails the condition.
  `challenge-processor` had the same pattern, because its partition Query returns the member lock
  (`MEMBER`) after the `DAY#` items, and a Query is no snapshot against concurrent transactions. It
  now reads the lock with its own consistent `GetItem` before the Query.
