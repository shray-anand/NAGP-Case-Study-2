---

description: "Task list for the Insights and the Manager View slice"
---

# Tasks: Insights and the Manager View

**Input**: design documents in `specs/006-insights-manager-view/`: [plan.md](plan.md),
[spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/) and [quickstart.md](quickstart.md). The canonical contracts were written
in the plan phase:
- [`contracts/openapi/insight.yaml`](../../contracts/openapi/insight.yaml): the two operations
- The consumed event schemas are unchanged. [`contracts/events/routing.json`](../../contracts/events/routing.json)
  gains its three rules in T027, with the aggregator's registration (research R11)

**Tests**: included, because the spec requires them (FR-011, FR-016, FR-030, FR-031, SC-003 to
SC-007) and the constitution's quality gates need unit tests for the aggregation and the privacy
policy, plus contract and authorization tests. Within each phase, write the test tasks first and
confirm they fail until the implementation lands.

**Contract test**: Insight's `ConformanceTests` already lists both operations in
`PendingOperationIds` (plan phase). T024 removes `getMyAnalytics` and T039 removes
`getTeamAnalytics`. US2's service track may finish before US1's, so whichever of the two finishes
last also removes the then-empty override. `dotnet test` stays green at every checkpoint.

**Response shapes**: every Insight integration test that checks a response body also checks it with
the factory's `AssertMatchesContract` against `insight.yaml`. Every event a Node test delivers is
built to pass `validateEvent` from `@teampulse/lambda-shared` against `envelope.schema.json` and its
event schema.

**The dispatcher beside slice 8** (FR-020, research R11): this slice changes only the dispatcher's
`src/functions.ts` registry (one entry), `package.json`, `Dockerfile` and its tests. It never edits
`src/delivery.ts`, `src/put-events.ts`, `src/routing.ts`, `src/dead-letters.ts`, `src/server.ts` or
any scheduling code. T055 checks this before the slice is finished.

**Organization**: tasks are grouped by user story (US1–US4 in spec.md). No new pins (research R1).
Pin Node packages with exact versions in each workspace's `package.json`, as slice 6 did.

**Field rules**: `data-model.md` is the canonical source for every item attribute, rule, read model,
validation rule, routing rule, log event and setting. Tasks cite it as `data-model.md` §N
`Entity.field` instead of repeating the constraints.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US4 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **Insight service:** `backend/services/insight/TeamPulse.Insight.Api/`, called `Insight.Api/`
  below. Root namespace `TeamPulse.Insight`. A query model (D16, research R2): `Application/`,
  `Infrastructure/` and `Api/`, and **no** `Domain/` folder
- **Insight tests:** `backend/services/insight/TeamPulse.Insight.Tests/`, called `Insight.Tests/`
  below
- **Rules written once:** `backend/services/insight/analytics-rules/`, called `analytics-rules/`
  below
- **Analytics aggregator:** `backend/lambdas/analytics-aggregator/`, called `aggregator/` below
  (`@teampulse/analytics-aggregator`)
- **Shared consumer module:** `backend/lambdas/shared/`, called `shared/` below (unchanged)
- **Dispatcher:** `infra/local/event-dispatcher/`, called `dispatcher/` below
- **Smoke checks:** `infra/local/smoke/src/`, called `smoke/` below
- **App:** `frontend/web/`. **Library:** `frontend/ui-components/`

Run `dotnet` commands from `backend/` and npm commands from the repository root. On this machine
Docker runs inside WSL: run `docker …` as
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" -- docker …`. The .NET and Node
integration tests need Docker (`DOCKER_HOST=tcp://localhost:2375`, CLAUDE.md).

Every C# file follows the CLAUDE.md conventions: XML documentation, regions in the fixed order,
one top-level type per file, explicit constructors with `private readonly` fields, and the D16
layout for a query model. DynamoDB is read only through `TeamPulse.BuildingBlocks.DynamoDb`
(`AddTeamPulseDynamoStore<TMarker>`, `DynamoStore<TMarker>.ReadAsync`) behind application ports.
Node code uses erasable TypeScript only (no enums, explicit `.ts` import extensions). App code uses
Svelte 5 runes and imports through `#lib/*` with explicit extensions.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: the new Node workspace, the project references, and the local resources and settings
that the service, the aggregator and the dispatcher need (research R1, R3, R11, R16).

- [ ] T001 [P] Prepare the Insight projects (research R2, D24):
  - In `Insight.Api/TeamPulse.Insight.Api.csproj`, reference
    `TeamPulse.BuildingBlocks.DynamoDb` beside `TeamPulse.BuildingBlocks`. No EF Core, no
    `TeamPulse.BuildingBlocks.Persistence`: Insight has no relational database.
  - In `backend/services/insight/Dockerfile`, copy `TeamPulse.BuildingBlocks.DynamoDb` for the
    restore and the build, as `backend/services/challenge/Dockerfile` does.
  - Check that `Insight.Tests/TeamPulse.Insight.Tests.csproj` reaches `DynamoDbContainerFixture`
    through `TeamPulse.BuildingBlocks.Testing`, as Challenge's does; add the reference if not.
  - Confirm with `dotnet build` and `docker compose build insight`.
- [ ] T002 [P] Create the `@teampulse/analytics-aggregator` workspace (research R1, R3):
  - Add `backend/lambdas/analytics-aggregator` to `workspaces` in the root `package.json`.
  - `aggregator/package.json`: name `@teampulse/analytics-aggregator`, `type: module`, `exports` →
    `./src/handler.ts`, scripts `test` (`node --test --test-concurrency=1 "test/**/*.test.ts"`) and
    `lint` (`tsc --noEmit -p tsconfig.json`), modelled on `challenge-processor/package.json`, with
    the same dependency versions (`@teampulse/lambda-shared`, `@aws-sdk/client-dynamodb`,
    `@aws-sdk/lib-dynamodb` `3.1169.0`; dev: `@types/node`, `testcontainers` `12.2.1`).
  - `aggregator/tsconfig.json` like `challenge-processor/tsconfig.json`, with `resolveJsonModule`
    and `../../services/insight/analytics-rules` reachable for the tests' JSON imports.
  - Run `npm install` to update `package-lock.json`. Check that `npm run lint` and `npm test`
    reach the workspace, with a placeholder `src/handler.ts` and one trivial test.
- [ ] T003 Prepare the dispatcher's package and image for the third function (research R11), after T002:
  - Add `@teampulse/analytics-aggregator` (workspace) to `dispatcher/package.json`, then
    `npm install`.
  - In `dispatcher/Dockerfile`, copy `backend/lambdas/analytics-aggregator/package.json` before
    `npm ci`, then `backend/lambdas/analytics-aggregator/src/` beside the existing function copies.
    The aggregator imports no rules file at run time.
  - Confirm that the image builds (`docker compose build event-dispatcher`). No other dispatcher
    file changes in this task.
- [ ] T004 [P] Add the local resource definitions (research R3, R10, R11):
  - `infra/local/dynamodb/tables.json`: two `CreateTable` inputs, `insight-user-daily` and
    `insight-team-daily`, each with keys `pk` (HASH, S) and `sk` (RANGE, S), `PAY_PER_REQUEST`, and
    `"timeToLiveAttribute": "expiresAt"` (`data-model.md` §1 `HabitRuns.expiresAt`, §2
    `HabitDayStatus.expiresAt`, §3 `MemberDay.expiresAt`, §5 `TeamBucket.expiresAt`).
  - `infra/local/elasticmq/elasticmq.conf`: an `analytics-aggregator-dlq {}` queue beside
    `challenge-processor-dlq`.
- [ ] T005 Configure the stack in `compose.yaml` and `.env.example` with the settings in `data-model.md` §13 `ConfigurationSetting.name` (depends on T003, T004):
  - **`insight`:** `AWS_REGION`, `UserDaily__ServiceUrl`, `UserDaily__TimeoutMs`,
    `TeamDaily__ServiceUrl` and `TeamDaily__TimeoutMs`, with §13's local values. The table names
    keep their defaults. No `depends_on` DynamoDB Local (research R16).
  - **`event-dispatcher`:** `ANALYTICS_AGGREGATOR_TABLE_NAME`,
    `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` and `ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL`. Memory
    stays at `192M` until T054 measures it.
  - **`.env.example`:** document `INSIGHTS_LOAD_MEMBERS` (default 10) and the `*__TimeoutMs`
    settings.
- [ ] T006 [P] Generate the app's Insight types: append `openapi-typescript ../../contracts/openapi/insight.yaml -o src/lib/api/generated/insight.d.ts` to the `generate` script in `frontend/web/package.json`, and check that `npm run build -w @teampulse/web` produces the file (git-ignored like the others).

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: the plumbing every story uses (research R2, R4, R5, R6, R9):
- the analytics rules, written once
- the shared calculations both sides read: run maintenance and deltas in the aggregator, completion
  rates and range rules in the service
- the aggregator's store access and the consumer wiring
- the Insight service's stores, ports, log class and endpoint group, and its test factory

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [ ] T007 [P] Write the analytics rules once (FR-002 to FR-004, FR-014, research R5, R6, R7):
  - `analytics-rules/README.md` states every term of `data-model.md` §6 `AnalyticsRules` (run,
    `streakOn`, streak trend, longest run in range, best streak, completion rate), §1's run
    maintenance over `HabitRuns.runs` (`setDay`), §7's deltas for `MemberDay.done` and
    `MemberDay.missed`, and §9's `TeamAggregatePolicy` rules, each with one worked example.
  - `analytics-rules/cases.json` holds every case in §6's minimum list, in §6's case format
    (`members`, `rates`, `policy`), with expectations worked out by hand. Include quickstart
    section 3's team: exercise shown with 3 contributors, sleep withheld with 1, and the all-types
    day equal to the exercise figure alone.
- [ ] T008 [P] Write `aggregator/test/projection.test.ts` against `analytics-rules/cases.json` `members` (research R4, R15):
  - Applying each case's `changes` in order with `setDay` yields `expected.runs`
    (`data-model.md` §1 `HabitRuns.runs`: sorted, non-overlapping, non-adjacent, both ends
    inclusive), and summing the deltas yields `expected.days` (§3 `MemberDay.done`,
    `MemberDay.missed`, never negative).
  - `deltas(old, new)` for every pair of none, `done` and `missed` (§7 "Deltas").
  - Intervals ending more than 400 days before the write are dropped (§1 `HabitRuns.runs`, R10),
    and the expiry helpers give §1 `HabitRuns.expiresAt` (write time + 400 days) and §2
    `HabitDayStatus.expiresAt`, §3 `MemberDay.expiresAt`, §5 `TeamBucket.expiresAt` (date + 400
    days, 00:00 UTC).
  - The newer-than rule of §2 (`occurredAt` greater, or equal with a greater `eventId` by ordinal).
- [ ] T009 [P] Write the Insight foundation's unit tests in `Insight.Tests/Unit/`:
  - `CompletionRateTests.cs`: every `rates` case in `analytics-rules/cases.json`, read from the
    file (`data-model.md` §6 `AnalyticsRules` completion rate: `null` at 0/0, halves rounded up).
  - `AnalyticsRangeRulesTests.cs`: every rule and message of `data-model.md` §10 `FieldRule.today`,
    `FieldRule.from`, `FieldRule.to` and `FieldRule.activityType`, at each boundary (today ± 1
    against a fixed UTC clock, today − 365, 1 and 90 days counting both ends, 91 days, a range
    ending tomorrow). Several failures give one message per field.
- [ ] T010 [P] Add the Insight test factory in `Insight.Tests/Integration/`:
  - `InsightFactory.cs`, modelled on `Challenge.Tests/Integration/ChallengeFactory.cs` without
    Postgres: two `DynamoDbContainerFixture` tables per test class (keys as in T004), a fixed
    `TimeProvider` so tests can set the service's UTC date, `UserDaily__ServiceUrl` and
    `TeamDaily__ServiceUrl` pointed at the fixture, and `AssertMatchesContract` against
    `insight.yaml`.
  - `TestMember.cs` and `TestMembers.cs`: employee, manager (with `managed_team_id`) and
    administrator tokens on three teams, with `TestTokens`, as in Challenge's tests.
  - `AnalyticsSeed.cs`: writes `data-model.md` §1 `HabitRuns`, §3 `MemberDay` and §5 `TeamBucket`
    items in their exact attribute formats (`HabitRuns.runs` as `"<start>/<end>"` strings,
    `TeamBucket.contributors` as a string set).

### Implementation for the foundation

- [ ] T011 Implement `aggregator/src/projection.ts`: `setDay`, the deltas, the newer-than comparison, the 400-day pruning of `HabitRuns.runs` and the expiry helpers, as pure functions (`data-model.md` §1 `HabitRuns.runs`, `HabitRuns.expiresAt`, §2 `HabitDayStatus.expiresAt`, §3 `MemberDay.expiresAt`, §5 `TeamBucket.expiresAt`, §7 `AggregatorProcessing`). Make T008 pass.
- [ ] T012 Implement `aggregator/src/store.ts` and the consumer wiring in `aggregator/src/handler.ts` (research R3, R4):
  - Settings through `functionSettingName('analytics-aggregator', …)` and `requireSetting`:
    `data-model.md` §13 `ConfigurationSetting.name` `ANALYTICS_AGGREGATOR_TABLE_NAME` (the
    consumer's own table, `ctx.tableName`, where the module writes §4 `ProcessedEvent`) and
    `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME`, read the way `challenge-processor` reads its settings.
  - `store.ts`: consistent `GetItem` reads of §1 `HabitRuns` (`HabitRuns.pk`, `HabitRuns.sk`) and
    §2 `HabitDayStatus` (`HabitDayStatus.pk`, `HabitDayStatus.sk`), `HabitRuns` first; builders for
    the conditioned writes, each naming its own `TableName`.
  - `handler.ts`: `createConsumer` accepting `ActivityLogged`, `StreakUpdated` and
    `HabitCompleted`, publishing nothing, with a `process` that returns an empty result for now.
  - A test harness `aggregator/test/harness.ts` like `challenge-processor/test/harness.ts`: DynamoDB
    Local through `testcontainers`, both tables created from `infra/local/dynamodb/tables.json`,
    event builders that pass `validateEvent`, and a stand-in SQS endpoint returning a real
    `MD5OfMessageBody`.
- [ ] T013 [P] Add `Insight.Api/Application/MemberAnalytics/CompletionRate.cs` (`data-model.md` §6 `AnalyticsRules` completion rate) and `Insight.Api/Application/Validation/AnalyticsRangeRules.cs` with `AnalyticsRange.cs` (`data-model.md` §10 `FieldRule.today`, `FieldRule.from`, `FieldRule.to`, `FieldRule.activityType`, taking the service's `TimeProvider` for `utcToday`), and the activity type list in `Insight.Api/Application/Validation/ActivityTypes.cs` (slice 4's five, in canonical order). Make T009 pass.
- [ ] T014 Add the Insight service's stores and wiring (depends on T001, T013):
  - `Insight.Api/Infrastructure/Stores/UserDailyStore.cs` and `TeamDailyStore.cs` (marker types),
    registered in `Insight.Api/Infrastructure/InfrastructureSetup.cs` with
    `AddTeamPulseDynamoStore<UserDailyStore>("UserDaily", "insight-user-daily")` and
    `AddTeamPulseDynamoStore<TeamDailyStore>("TeamDaily", "insight-team-daily")`
    (`data-model.md` §13 `ConfigurationSetting.name` `UserDaily__TableName`,
    `UserDaily__ServiceUrl`, `UserDaily__TimeoutMs`, `TeamDaily__TableName`,
    `TeamDaily__ServiceUrl`, `TeamDaily__TimeoutMs`).
  - `Insight.Api/Application/Abstractions/AnalyticsStoreUnavailableException.cs`, carrying the
    failure kind of `DynamoStoreUnavailableException`.
  - `Insight.Api/Application/ApplicationSetup.cs`, `Insight.Api/Application/InsightLog.cs` (an
    empty partial class for the §12 `LogEvent` entries each story adds), `Insight.Api/Api/ApiResults.cs`
    (validation problems, `503` `AnalyticsUnavailable` with `analytics_read_failed` and its `kind`)
    and `Insight.Api/Api/InsightEndpoints.cs` (a route group under `/api/insights` requiring a
    session).
  - Wire them in `Insight.Api/Program.cs`. `HealthTests` and `ConformanceTests` stay green.

**Checkpoint**: the rules are written, the aggregator's pure functions pass their cases, the
aggregator loads with its settings, and the Insight service starts with both stores. `dotnet test`
and `npm test` are green.

---

## Phase 3: User Story 1 - Member sees their own analytics (Priority: P1) 🎯 MVP

**Goal**: a member opens Analytics and sees their done and missed counts, completion rate, daily
series and streak trend per activity type for a range, filtered by type and range, mirrored in the
URL. Only they can read it.

**Independent Test**: as a fresh member with two habits of different types, log several days
(seeding past days on the bus), open Analytics, and check every figure and chart against the log;
change the filters and reload (spec US1, quickstart section 2).

### Tests for User Story 1

- [ ] T015 [P] [US1] Write `aggregator/test/handler.integration.test.ts` for the member side, against DynamoDB Local with T012's harness (`data-model.md` §7 `AggregatorProcessing`):
  - `ActivityLogged` done: §1 `HabitRuns.runs`, `HabitRuns.activityType`, `HabitRuns.version` = 1,
    `HabitRuns.updatedAt`, `HabitRuns.expiresAt`; §2 `HabitDayStatus.status`,
    `HabitDayStatus.changedAt`, `HabitDayStatus.eventId`; §3 `MemberDay.done` = 1,
    `MemberDay.date`, `MemberDay.activityType`, `MemberDay.expiresAt`.
  - A correction to missed: `MemberDay.done` 0, `MemberDay.missed` 1, the run removed,
    `HabitRuns.version` 2. A newer change with the same status rewrites `HabitDayStatus` with zero
    deltas. An older change is `stale`: nothing written, no §4 `ProcessedEvent`.
  - `StreakUpdated` sets `HabitRuns.longestStreak`, `HabitRuns.streakChangedAt` and
    `HabitRuns.streakEventId`; one arriving before any `ActivityLogged` creates `HabitRuns` without
    `HabitRuns.activityType` and with empty `HabitRuns.runs`; a later `ActivityLogged` fills in the
    type. An older `StreakUpdated` is `stale`.
  - `HabitCompleted` sets `HabitRuns.completedOn` (UTC date of `occurredAt`) and adds 1 to
    `MemberDay.completed` for that date and type; a second one is `unchanged`.
  - Nothing is published (`outgoing` empty). `event_processed` carries the §12 `LogEvent`
    `outcome` and IDs only: no activity type, status, date or count.
- [ ] T016 [P] [US1] Write the Insight member tests:
  - `Insight.Tests/Unit/StreakTrendTests.cs`: every `members` case's `expected.trend` in
    `analytics-rules/cases.json`, and longest run in range and best streak (`data-model.md` §6
    `AnalyticsRules`), including a run that starts before the range and `HabitRuns.longestStreak`
    above every run in range.
  - `Insight.Tests/Integration/MyAnalyticsTests.cs`: `getMyAnalytics` over seeded items gives
    every field of `data-model.md` §9 `MemberAnalytics` (`from`, `to`, `activityType`, `total`,
    `days` with one entry per date, `activityTypes` with all five types in canonical order or only
    the filtered one, `streakTrend`, `longestRunInRange`, `bestStreak`); `completionRate` `null`
    with no entries; `completed` counted; an empty range all zeros; `400` with §10's messages; only
    the caller's own `pk` is read (another member's seeded items never appear). Every body passes
    `AssertMatchesContract`.
  - `Insight.Tests/Integration/StoreOutageTests.cs`: with `UserDaily__ServiceUrl` unreachable or
    the table missing, `503` `AnalyticsUnavailable` and `analytics_read_failed` with its `kind`
    (§12 `LogEvent`), and no stack trace in the body.
  - `Insight.Tests/Integration/EndpointEnumerationTests.cs`: every `/api/insights` operation
    requires a session (`401`); no operation takes a user ID; `/api/insights/users/{id}` and other
    unknown paths answer `404`.
  - `Insight.Tests/Integration/ActivityTypeListTests.cs`: the service's activity types equal the
    `ActivityType` enum in `habit.yaml` and in `insight.yaml`, in the same order.
- [ ] T017 [P] [US1] Write the dispatcher's registration tests (research R11, R15): extend `dispatcher/test/startup.test.ts` so the shipped routing file targets `streak-processor`, `challenge-processor` and `analytics-aggregator`, `FUNCTIONS` has `analytics-aggregator`, startup refuses a missing `ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL`, and `loadHandlers` fails without `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` (`data-model.md` §13 `ConfigurationSetting.name`). Extend `dispatcher/test/routing.test.ts` for the three rules by `data-model.md` §11 `RoutingRule.name`, `RoutingRule.source`, `RoutingRule.detailType` and `RoutingRule.targets`, and that the five existing rules are unchanged. The delivery, retry and dead-letter tests are not edited.
- [ ] T018 [P] [US1] Write `frontend/ui-components/src/components/tp-trend-chart/tp-trend-chart.spec.tsx` and extend `frontend/ui-components/src/tokens/contrast.test.ts` ([contracts/ui-components.md](contracts/ui-components.md), research R14):
  - `kind` `line` and `bar`; `max` and `unit`; a `null` value drawn as a gap; a `withheld` point
    drawn as a hatched band with `withheldText`; the legend from `series[].label` and `colorIndex`;
    the values-table toggle listing every point (withheld ones as `withheldText`); `state`
    `loading`, `empty` (with `emptyText`) and `unavailable`; the `caption` as the accessible name;
    the documented parts.
  - Contrast: `--tp-color-trend-1` to `-5`, `--tp-color-trend-axis-text` and
    `--tp-color-trend-withheld` against `--tp-color-surface`, at the ratios the contract states.
- [ ] T019 [P] [US1] Write the app's own-analytics tests in `frontend/web/src/tests/` ([contracts/web-routes.md](contracts/web-routes.md)):
  - `url-filters.test.ts`: `readAnalyticsFilters` and `writeAnalyticsFilters` round-trip every
    `ANALYTICS_RANGES` value and a custom range; the default (`data-model.md` §14
    `AppAnalyticsState` filters: `range = '30'`, all types); presets derive `from` and `to` from the
    given today; an invalid or out-of-bounds URL value falls back to the default.
  - `analytics.test.ts`: `completionSeries`, `doneSeries`, `streakSeries` and `activityTypeColor`
    copy figures without computing any; a `null` completion rate becomes `{ value: null }`.
  - `insight-api-client.test.ts`: `insightApi.getMine` sends `today`, `from`, `to` and
    `activityType` only when set.
  - `analytics-page.test.ts`: the own section's states (§14 `AppAnalyticsState` `mineState`:
    `loading`, `ready`, `unavailable` with a retry, empty with the link to `/habits`); a filter
    change re-reads once after the 250 ms debounce, updates the URL with `replace: true`, and drops
    a late older response. With a client that answers at once, the visible charts follow a filter
    change within 1 s (SC-008, second half).
  - `navigation.test.ts`: "Analytics" after "Challenges" for every role.
  - `components-registered.test.ts`: `tp-trend-chart` is registered.

### Implementation for User Story 1

- [ ] T020 [US1] Implement the member side of `aggregator/src/handler.ts` (depends on T011, T012; `data-model.md` §7 `AggregatorProcessing`, research R4):
  - `ActivityLogged`: read `HabitRuns`, then `HabitDayStatus`; `stale` unless newer (§2); else one
    transaction: `HabitRuns` (`HabitRuns.runs` via `setDay`, `HabitRuns.activityType` if absent,
    `HabitRuns.version + 1`, `HabitRuns.updatedAt`, `HabitRuns.expiresAt`, conditioned on the read
    `HabitRuns.version` or `attribute_not_exists(pk)`); `HabitDayStatus` Put
    (`HabitDayStatus.status`, `HabitDayStatus.changedAt`, `HabitDayStatus.eventId`,
    `HabitDayStatus.expiresAt`); `MemberDay` `ADD` of the deltas, keyed by `MemberDay.pk` and
    `MemberDay.sk` (`MemberDay.done`, `MemberDay.missed`, `MemberDay.date`,
    `MemberDay.activityType`, `MemberDay.expiresAt`).
  - `StreakUpdated`: `HabitRuns.longestStreak`, `HabitRuns.streakChangedAt`,
    `HabitRuns.streakEventId`, version-checked; created with `HabitRuns.habitId` and empty
    `HabitRuns.runs` when absent.
  - `HabitCompleted`: `unchanged` when `HabitRuns.completedOn` is set; else `HabitRuns.completedOn`,
    `HabitRuns.activityType` if absent, and `MemberDay.completed` `ADD 1` on that date and type.
  - Outcomes `applied`, `stale`, `unchanged` (§12 `LogEvent` `event_processed`). Make T015 pass.
- [ ] T021 [US1] Add the streak trend in `Insight.Api/Application/MemberAnalytics/StreakTrend.cs`: from `HabitRuns.runs` and `HabitRuns.longestStreak` of the member's habits with a `HabitRuns.activityType`, compute the daily streak trend, longest run in range and best streak per type (`data-model.md` §6 `AnalyticsRules`). Make `StreakTrendTests` pass.
- [ ] T022 [US1] Add `Insight.Api/Application/Abstractions/IMemberAnalyticsQueries.cs` and `Insight.Api/Infrastructure/Stores/DynamoMemberAnalyticsQueries.cs` (depends on T014): one `Query` on `USER#<sub>` with `sk BETWEEN DAY#<from> AND DAY#<to>#~` for `MemberDay` (`data-model.md` §3 `MemberDay.sk`), and one `Query` with `begins_with(sk, "RUNS#")` for `HabitRuns`, both through `DynamoStore<UserDailyStore>.ReadAsync`, paging to the end. The key comes from the caller's `sub` only. Store failures become `AnalyticsStoreUnavailableException`.
- [ ] T023 [US1] Add `Insight.Api/Application/MemberAnalytics/Queries/GetMyAnalyticsQuery.cs` and `GetMyAnalyticsHandler.cs`, with `Insight.Api/Application/MemberAnalytics/Models/MemberAnalyticsModel.cs`, `MemberFigureModel.cs`, `MemberDayFigureModel.cs`, `MemberActivityTypeModel.cs` and `StreakPointModel.cs`: validate with `AnalyticsRangeRules`, read through the port, and build every field of `data-model.md` §9 `MemberAnalytics` (`MemberFigure` with `CompletionRate`, a day for every date, all five types or the filtered one). Returns `Result<MemberAnalyticsModel>` (`503` on `AnalyticsStoreUnavailableException`).
- [ ] T024 [US1] Add `Insight.Api/Api/MemberAnalytics/MemberAnalyticsEndpoints.cs` with `Contracts/MemberAnalyticsResponse.cs` (and its figure records): `GET /api/insights/me` with `today`, `from`, `to` and `activityType` (depends on T023). Remove `getMyAnalytics` from `PendingOperationIds` in `Insight.Tests/ConformanceTests.cs`; if `getTeamAnalytics` is already gone (T039 done first), remove the now-empty override too. Make T016 pass.
- [ ] T025 [P] [US1] Add the trend tokens `--tp-color-trend-1` to `-5`, `--tp-color-trend-grid`, `--tp-color-trend-axis-text` and `--tp-color-trend-withheld` to `frontend/ui-components/src/tokens/tokens.css`, and `frontend/ui-components/src/components/tp-trend-chart/` (`tp-trend-chart.tsx`, `tp-trend-chart.css`) as [contracts/ui-components.md](contracts/ui-components.md) defines it: an SVG chart, the hatched withheld band, the values table, the legend and the states. Add it to the preview `frontend/ui-components/src/index.html` and the library's typings, and register it in the app's component registration. Make T018 pass.
- [ ] T026 [US1] Add the app's own analytics (depends on T006, T025; [contracts/web-routes.md](contracts/web-routes.md)):
  - `insightApi.getMine` in `frontend/web/src/lib/api/client.ts`, typed from `insight.d.ts`.
  - `ANALYTICS_RANGES`, `DEFAULT_ANALYTICS_RANGE`, `readAnalyticsFilters` and
    `writeAnalyticsFilters` in `frontend/web/src/lib/url-filters.ts`.
  - `frontend/web/src/lib/analytics.ts` with `completionSeries`, `doneSeries`, `streakSeries` and
    `activityTypeColor` (and `anyWithheld`, used from US2 on).
  - "Analytics" (`/analytics`) for every role after "Challenges" in
    `frontend/web/src/lib/navigation.ts`.
  - `frontend/web/src/routes/(app)/analytics/+page.svelte`: the filters as `data-model.md` §14
    `AppAnalyticsState` filters (type select, range presets, custom dates with `min` today − 365
    and `max` today, never more than 90 days apart), the "You" section with its summary line and
    three `tp-trend-chart`s, and §14 `AppAnalyticsState` `mine` and `mineState` as runes, the
    series `$derived`.
  - Make T019 pass.
- [ ] T027 [US1] Register the aggregator in the dispatcher and route to it (depends on T003, T020; research R11, FR-019, FR-020):
  - Add `['analytics-aggregator', …]` to `FUNCTIONS` in `dispatcher/src/functions.ts`, with a
    `specs/006-insights-manager-view research R11` comment as for `challenge-processor`. Nothing
    else in `dispatcher/src/` changes.
  - Add the three rules of `data-model.md` §11, each with its `RoutingRule.name`,
    `RoutingRule.source`, `RoutingRule.detailType` and `RoutingRule.targets`
    (`activity-logged-to-analytics-aggregator`, `streak-updated-to-analytics-aggregator`,
    `habit-completed-to-analytics-aggregator`), to `contracts/events/routing.json`, after the
    existing five.
  - Make T017 pass, and keep every other dispatcher test green unchanged.
- [ ] T028 [US1] Start the `insights` smoke check (research R15, quickstart sections 2 and 6):
  - `smoke/insight-client.ts`: `getMine` and `getTeam` with `today`, `from`, `to` and
    `activityType`, returning status and body.
  - `smoke/checks/insights.ts`, added to `CHECK_NAMES` in `smoke/registry.ts` (so `all` runs it):
    create the run's team "Smoke Insights <run>" and four members; three create an exercise habit
    and one also a sleep habit. With `smoke/bus-seed.ts`, seed past done days for member 1's
    exercise habit, then log today as done through Tracking. Within 10 s member 1's own analytics
    show the seeded and today's days, the completion rate, and an exercise streak trend ending at
    the seeded run's length + 1 today. Every body is checked against `insight.yaml`'s schemas.

**Checkpoint**: a member logs days and reads their own figures and trends on `/analytics`, through
the real pipeline. MVP.

---

## Phase 4: User Story 2 - Manager sees their team's trends, never a person (Priority: P1)

**Goal**: managers (their own and managed team) and administrators (any team) read a team's
aggregates per day and activity type. Buckets with fewer than 3 contributors are withheld, combined
figures come only from shown buckets, and no response carries a member's identity or figures.

**Independent Test**: with a team of four and a team of two, seed done and missed days, then read
both teams as a manager, an administrator and members, and check shown and withheld buckets,
totals, refusals and that no member ID appears (spec US2, quickstart sections 3 and 4).

### Tests for User Story 2

- [ ] T029 [P] [US2] Write `aggregator/test/team.integration.test.ts` against DynamoDB Local (`data-model.md` §5 `TeamBucket`, §7 `AggregatorProcessing`):
  - An `ActivityLogged` adds its deltas to `TeamBucket.done` and `TeamBucket.missed` and adds the
    member to `TeamBucket.contributors`, with `TeamBucket.teamId`, `TeamBucket.date`,
    `TeamBucket.activityType` and `TeamBucket.expiresAt`, in the same transaction as the member's
    items (one failing condition leaves both tables unchanged).
  - A correction moves the bucket's counts and keeps the contributor; two members of one team
    logging the same type and day at once both count (`TransactionConflict` retried); a stale
    change and a `HabitCompleted` don't touch `insight-team-daily`.
  - A day logged by the team's manager (an `ActivityLogged` carrying the team's `teamId`) counts in
    the bucket like any member's (FR-013): the aggregator doesn't look at roles.
  - The transaction holds at most 5 items (§7 "Transaction size").
- [ ] T030 [P] [US2] Write `Insight.Tests/Unit/TeamAggregatePolicyTests.cs` (FR-010, FR-011, FR-014, research R7):
  - Every `policy` case in `analytics-rules/cases.json`, read from the file.
  - Buckets at 0 (missing), 1, 2 and 3 contributors against `data-model.md` §9
    `TeamAggregatePolicy` `MinimumGroupSize`; a shown figure's fields and a withheld figure's
    `null`s; combined figures over mixed buckets (sums of shown only, contributors as the union's
    size); a combined figure with no shown bucket is withheld.
  - A **subtraction property test** (research R7, D25): random buckets over random days and types
    (fixed seed, printed on failure). Changing a withheld bucket's `done`, `missed` and
    contributors (keeping it under 3) leaves every shown figure of the response unchanged: each
    single bucket, each day's all-types figure, each type's total and the range total. So no
    difference of shown figures can reveal a withheld bucket.
- [ ] T031 [P] [US2] Write `Insight.Tests/Unit/TeamAccessTests.cs`: every caller role (`employee`, `manager`, `admin`) against their own team, their managed team, another existing team and an unknown team, per `data-model.md` §8 `TeamAccess`; a manager with no `managed_team_id`; a token with no `team_id`.
- [ ] T032 [P] [US2] Write the Insight team integration tests in `Insight.Tests/Integration/`:
  - `TeamAnalyticsTests.cs`: `getTeamAnalytics` over seeded `TeamBucket` items gives every rule of
    `data-model.md` §9 `TeamAggregatePolicy` (`minimumGroupSize` 3, `days`, `activityTypes[T].days`,
    `activityTypes[T].total`, `total`), with withheld buckets and quickstart section 3's exercise
    and sleep example; `400` with §10's messages; a non-UUID `teamId` answers `404` (§10
    `FieldRule.teamId`). Every body passes `AssertMatchesContract`.
  - `PrivacyMatrixTests.cs` (FR-031, SC-006, SC-007): employee, manager (own, managed, other) and
    administrator tokens against both operations; `403` `TeamNotAllowed` with one identical problem
    for existing and unknown teams; no team response contains a UUID other than the team ID, nor a
    figure for a bucket under 3; every combined figure equals the sum of the shown buckets it
    covers; a manager's `getMyAnalytics` returns only their own seeded items.
  - Extend `StoreOutageTests.cs` (`TeamDaily__ServiceUrl` unreachable → `503`) and
    `EndpointEnumerationTests.cs` for `getTeamAnalytics`.
  - `LogPrivacyTests.cs`: a team read logs `team_analytics_read` and a refusal
    `team_analytics_refused`, with `teamId` only (§12 `LogEvent`); `SensitiveValueScan` finds no
    activity type, status, date, count or rate next to a user ID in any Insight log entry.
- [ ] T033 [P] [US2] Write the app's team view tests in `frontend/web/src/tests/`:
  - `manager-guard.test.ts`: `/manager` sends an `employee` to `/analytics` and lets `manager` and
    `admin` through.
  - `manager-page.test.ts`: a manager sees `data-model.md` §14 `AppAnalyticsState` `teamId` =
    `managedTeamId`; an administrator without a `team` parameter sees the picker listing
    `allTeams()` by name, and choosing one writes `team` to the URL; the states `loading`,
    `unavailable`, `forbidden` ("You can't view this team's analytics.") and all-withheld; the
    withheld note of web-routes.md when `anyWithheld` is true, and "Not enough contributors in this
    period" for a withheld summary.
  - Extend `analytics.test.ts` (a withheld team figure becomes `{ value: null, withheld: true }`,
    never 0; `anyWithheld`), `insight-api-client.test.ts` (`getTeam`) and `navigation.test.ts`
    ("Team view" after "Analytics" for managers and administrators only).

### Implementation for User Story 2

- [ ] T034 [US2] Add the team bucket write to the `ActivityLogged` transaction in `aggregator/src/handler.ts` and `aggregator/src/store.ts`: an `Update` of `data-model.md` §5 `TeamBucket` (`TeamBucket.pk`, `TeamBucket.sk`, `TeamBucket.teamId`, `TeamBucket.date`, `TeamBucket.activityType`, `ADD TeamBucket.done`, `TeamBucket.missed` with the deltas, `ADD TeamBucket.contributors` with the member's ID, `TeamBucket.expiresAt`) on `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME`. Make T029 pass, and keep T015 green.
- [ ] T035 [P] [US2] Add `Insight.Api/Application/Privacy/TeamAggregatePolicy.cs` and `Insight.Api/Application/TeamAnalytics/Models/TeamFigureModel.cs`, `TeamDayFigureModel.cs`, `TeamActivityTypeModel.cs` and `TeamAnalyticsModel.cs`: the only code that decides whether a bucket or a combined figure is shown (`data-model.md` §9 `TeamAggregatePolicy` `MinimumGroupSize`, bucket, shown figure, withheld figure, combined figure). The contributor sets never leave this class. Make T030 pass.
- [ ] T036 [P] [US2] Add `Insight.Api/Application/Privacy/TeamAccess.cs` and `CallerContext` reading (`role`, `team_id`, `managed_team_id` from the session) per `data-model.md` §8 `TeamAccess`. Make T031 pass.
- [ ] T037 [US2] Add `Insight.Api/Application/Abstractions/ITeamAnalyticsQueries.cs` and `Insight.Api/Infrastructure/Stores/DynamoTeamAnalyticsQueries.cs` (depends on T014): one `Query` on `TEAM#<teamId>` with `sk BETWEEN DAY#<from> AND DAY#<to>#~` (`data-model.md` §5 `TeamBucket.sk`) through `DynamoStore<TeamDailyStore>.ReadAsync`, paging to the end, returning `TeamBucket.date`, `TeamBucket.activityType`, `TeamBucket.done`, `TeamBucket.missed` and `TeamBucket.contributors` to the policy only. Store failures become `AnalyticsStoreUnavailableException`.
- [ ] T038 [US2] Add `Insight.Api/Application/TeamAnalytics/Queries/GetTeamAnalyticsQuery.cs` and `GetTeamAnalyticsHandler.cs` (depends on T035–T037): range rules, then `TeamAccess` (`403` before any read, logging `team_analytics_refused`), then the read and `TeamAggregatePolicy` for every figure of `data-model.md` §9 `TeamAnalytics`, logging `team_analytics_read` (§12 `LogEvent`).
- [ ] T039 [US2] Add `Insight.Api/Api/TeamAnalytics/TeamAnalyticsEndpoints.cs` with `Contracts/TeamAnalyticsResponse.cs` and its figure records (shown and withheld shapes as `insight.yaml` defines them): `GET /api/insights/teams/{teamId:guid}` (the route constraint is `data-model.md` §10 `FieldRule.teamId`: anything but a UUID answers `404`), `403` `TeamNotAllowed`, `503` `AnalyticsUnavailable`. Remove `getTeamAnalytics` from `PendingOperationIds` in `Insight.Tests/ConformanceTests.cs`; if `getMyAnalytics` is already gone (T024 done first), remove the now-empty override too. Make T032 pass.
- [ ] T040 [US2] Add the team view to the app (depends on T026; [contracts/web-routes.md](contracts/web-routes.md)):
  - `insightApi.getTeam` in `frontend/web/src/lib/api/client.ts`.
  - "Team view" (`/manager`) for managers and administrators after "Analytics" in
    `frontend/web/src/lib/navigation.ts`.
  - `frontend/web/src/routes/(app)/manager/+layout.ts`: the guard, as `admin/+layout.ts`.
  - `frontend/web/src/routes/(app)/manager/+page.svelte`: the filters (and `team` for
    administrators, with the picker from `allTeams()`), the team's summary, a completion-rate chart
    over all types and per type, a done-count chart per type, the withheld note, and the states,
    with `data-model.md` §14 `AppAnalyticsState` `teamId`, `team` and `teamState` as runes.
  - Make T033 pass.
- [ ] T041 [US2] Extend `smoke/checks/insights.ts` (quickstart sections 3 and 4): register a fifth account, make it the manager of the run's team through Identity's administration API, and sign it in again. Members 2 and 3 log today's exercise as done and member 4 today's sleep. Within 10 s the manager's `getTeam` shows today's exercise bucket with 3 contributors and the sleep bucket withheld, the all-types figure for today equals the exercise figure, and the body has no UUID but the team ID. The manager is refused another team (`403`) and gets `404` on `/api/insights/users/<member 1>`. The administrator reads the team too.

**Checkpoint**: managers and administrators read team trends with suppression; nobody reads anyone
else's figures. US1 and US2 together are the slice's walkthrough.

---

## Phase 5: User Story 3 - Analytics follow the event pipeline reliably (Priority: P1)

**Goal**: whatever order events arrive in and however often, the figures equal those of the final
statuses; failures end in the aggregator's dead-letter queue; logs and traces carry the correlation
ID and nothing private; the dispatcher's delivery code is untouched.

**Independent Test**: deliver a member's events again, shuffled and repeated, and compare every
figure with the one computed from the final statuses; send an invalid event and find it in the
dead-letter queue; search the logs (spec US3, quickstart section 5).

### Tests for User Story 3

- [ ] T042 [P] [US3] Write `aggregator/test/ordering.property.test.ts` (FR-016, SC-003, research R15): random members in two teams, random habits of random types, random day histories with corrections, `StreakUpdated` (some before their `ActivityLogged`) and `HabitCompleted`, delivered in at least 100 shuffled orders with repeats against DynamoDB Local. Afterwards every `data-model.md` §3 `MemberDay` (`MemberDay.done`, `MemberDay.missed`, `MemberDay.completed`), §1 `HabitRuns.runs` and `HabitRuns.longestStreak`, and §5 `TeamBucket` (`TeamBucket.done`, `TeamBucket.missed`, `TeamBucket.contributors`) equals the one computed directly from the final statuses with `projection.ts`. The seed comes from `ANALYTICS_PROPERTY_SEED` when set and is printed on failure.
- [ ] T043 [P] [US3] Write `aggregator/test/redelivery.integration.test.ts` (FR-016, FR-017, SC-004, spec US3 scenarios 2, 5 and 6):
  - Every event of a history delivered a second time changes no item in either table (outcome
    `duplicate` from `data-model.md` §4 `ProcessedEvent`).
  - Concurrent logs of two habits of one member, same type and day, both count: the two
    transactions collide on the shared §3 `MemberDay` item (`TransactionConflict`, retried by the
    module).
  - Two concurrent changes of the *same* habit on different days both apply: the loser fails its
    §1 `HabitRuns.version` condition (`ConditionalCheckFailed`) and is retried.
  - An invalid envelope or payload is dead-lettered **on the first attempt, without retries**:
    `event_rejected`, one message in the dead-letter queue (the harness's stand-in SQS), nothing
    written, and the handler resolves (slice 5, D22).
  - With both tables unreachable, the handler rejects and writes no §4 `ProcessedEvent`, so the
    platform retries and then dead-letters it; the dispatcher's existing retry tests cover that
    delivery path, which this slice doesn't change.
- [ ] T044 [P] [US3] Write `aggregator/test/telemetry.test.ts` (FR-032, FR-033): `event_processed` carries the envelope's `correlationId` and the trace context, and its fields hold only the IDs and the outcome of `data-model.md` §12 `LogEvent` (no activity type, status, date, count or rate); a dead-lettered event's log entries hold no habit name.

### Implementation for User Story 3

- [ ] T045 [US3] Harden `aggregator/src/handler.ts` and `aggregator/src/store.ts` until T042–T044 pass: reads strictly `HabitRuns` first (the version guard), every write conditioned per `data-model.md` §1 `HabitRuns.version`, retries left to the shared module, and no field of §12's "never carry" list in any log or span attribute. Record any rule clarification in `analytics-rules/README.md` and research.md R18.
- [ ] T046 [US3] Extend `smoke/checks/insights.ts` (quickstart section 5, research R15): republish one seeded `ActivityLogged` through `smoke/bus-seed.ts` with the same `eventId`; member 1's own figures and the team's buckets are unchanged after 5 s. Under the log request's correlation ID, Loki holds `event_processed` from `analytics-aggregator` (`{service_name="analytics-aggregator"} | correlationId="…"`); `/_local/dead-letters?function=analytics-aggregator` holds nothing from this run.

**Checkpoint**: the pipeline is proven order-independent and idempotent, with failures dead-lettered
and logs free of member data.

---

## Phase 6: User Story 4 - Members see how their team is doing (Priority: P3)

**Goal**: on Analytics, every member also sees their own team's aggregates, with the same
suppression as the manager view.

**Independent Test**: as a member of the four-person team from US2, open Analytics and check that
"Your team" shows the same figures and gaps as the manager's view; as the only member of a team,
see that there aren't enough contributors yet (spec US4, quickstart section 3).

### Tests for User Story 4

- [ ] T047 [P] [US4] Extend `frontend/web/src/tests/analytics-page.test.ts`: the "Your team" section reads `getTeam` with the session's `teamId` (`data-model.md` §14 `AppAnalyticsState` `team`, `teamState`); its states, including all-withheld ("Not enough contributors in this period yet. …") and `forbidden`; a failing team read leaves the own section unaffected, and the reverse; the withheld note appears only when `anyWithheld` is true.

### Implementation for User Story 4

- [ ] T048 [US4] Add the "Your team" section to `frontend/web/src/routes/(app)/analytics/+page.svelte` (depends on T040): the team's completion-rate chart and summary, the same filters as the own section, the withheld note and the states of [contracts/web-routes.md](contracts/web-routes.md). Make T047 pass.
- [ ] T049 [US4] Extend `smoke/checks/insights.ts`: member 4 (an employee) reads their own team's analytics with the same figures as the manager, is refused another team (`403`), and a member of a one-person team created by the check sees every bucket withheld.

**Checkpoint**: all four user stories work.

---

## Phase 7: Polish & cross-cutting concerns

**Purpose**: the privacy scan, load, documentation and the final checks that span every story.

- [ ] T050 Finish `smoke/checks/insights.ts` with the privacy scan (FR-032, SC-009), using `smoke/loki.ts`: under the run's correlation IDs, no entry from insight, the dispatcher or analytics-aggregator, no event in `/_local/events` and nothing in `/_local/dead-letters?function=analytics-aggregator` contains a habit name or a session token; no insight or analytics-aggregator entry contains an activity type or a status next to a user ID.
- [ ] T051 [P] Write the named-only `insights-load` check in `smoke/checks/insights-load.ts`, and add it to `NAMED_ONLY_CHECK_NAMES` in `smoke/registry.ts` (SC-001, SC-002, SC-008, research R12):
  - `INSIGHTS_LOAD_MEMBERS` members (default 10, `data-model.md` §13
    `ConfigurationSetting.name`) in one fresh team each create an exercise habit, then log today as
    done at once through the API (the burst).
  - Each member polls `getMine` every 1 s from the moment its `PUT` returns; require a 95th
    percentile of at most 5 s, and print it (SC-001).
  - SC-002 is sampled once per bucket. The team's exercise bucket for today is the first sample:
    the time from the third member's `PUT` until `getTeam` shows it, polled every 1 s. It must count
    every member within 10 s. Three of the members also have a habit of each other type; after the
    burst, for each of those four types in turn, the three log it as done at once, giving one more
    sample each. Require all five samples within 5 s (with five samples the 95th percentile is
    their maximum), and print them.
  - Seed 90 days on the bus for one member and two types (research R12), then time 20 reads each
    of a 90-day `getMine` and `getTeam`, for one type and for all; print the 95th percentiles
    against SC-008's 1 s.
  - If the 5 s target is missed on DynamoDB Local, print the measurement and record it in research
    R18 (research R12).
- [ ] T052 [P] Update `README.md`: an analytics section (own analytics, the team view, who may read which team, the minimum group size of 3 and why combined figures can look smaller than expected), the walkthrough's "view analytics" step (SC-010), the new smoke checks, and the `/_local/dead-letters` command for `analytics-aggregator`.
- [ ] T053 [P] Update `CLAUDE.md`: repository status (slice 7 is built), Insight's query-model layout (no `Domain/`), the `@teampulse/analytics-aggregator` workspace and its tests (`ANALYTICS_PROPERTY_SEED`), `analytics-rules/`, and the `insights` and `insights-load` smoke checks.
- [ ] T054 Measure the dispatcher's memory with three functions under `insights-load`, and raise its Compose limit above `192M` only if needed. Check that `.github/workflows/ci.yml` reaches `@teampulse/analytics-aggregator` and Insight's container tests. Record both in research.md R18.
- [ ] T055 [P] Check the dispatcher boundary (FR-020, research R11): `git diff main -- infra/local/event-dispatcher` touches only `src/functions.ts` (one registry entry), `package.json`, `Dockerfile` and `test/`; `src/delivery.ts`, `src/put-events.ts`, `src/routing.ts`, `src/dead-letters.ts`, `src/server.ts` and any scheduling code are unchanged. Note in research.md R18 the merge points with slice 8 (the `FUNCTIONS` map, `routing.json`, `compose.yaml`, `elasticmq.conf`, the root `package.json`), all additive.
- [ ] T056 [P] Re-read `docs/architecture/system-design.md` D16, D24, D25 and sections 3, 3.1, 4.3, 5, 8, 9 and 10 against what was built. Fix any drift there, in this feature's [contracts/](contracts/) or in the repository's root `contracts/`, before finishing.
- [ ] T057 Run every check and record the results in research.md R18 (SC-003 to SC-007):
  - `dotnet build` and `dotnet test` from `backend/`.
  - `npm run build`, `npm run lint` and `npm test` from the root.
  - `docker compose up -d --build --wait`, then `docker compose run --rm smoke`, `smoke insights`
    and, on a freshly reset stack, `smoke insights-load`.
- [ ] T058 Run [quickstart.md](quickstart.md) end to end on a fresh installation (`docker compose down -v` first), including the timed walkthrough (SC-010, under 10 minutes). Fix anything that doesn't match, in the code or in quickstart.md.

---

## Dependencies & execution order

### Phase dependencies

- **Setup (Phase 1):** no dependencies. T003 needs T002; T005 needs T003 and T004.
- **Foundational (Phase 2):** needs Setup, and blocks every story. T011 needs T008; T012 needs
  T002 and T004; T013 needs T009; T014 needs T001 and T013.
- **US1 (Phase 3):** needs Foundational. T027 needs T003 and T020; T028 needs T024 and T027.
- **US2 (Phase 4):** the aggregator track (T029, T034) needs T020; the service track (T030–T032,
  T035–T039) needs only Foundational and can run alongside US1; the UI (T033, T040) needs T026;
  the smoke step (T041) needs T028.
- **US3 (Phase 5):** needs T034 (team buckets are part of every history). T046 also needs T027
  (the smoke check goes through the dispatcher).
- **US4 (Phase 6):** needs US2's endpoint (T039) and team view (T040).
- **Polish (Phase 7):** needs every story to be complete.

### User story dependencies

- **US1 (P1):** the MVP. It needs only Foundational.
- **US2 (P1):** its service side is independent of US1; its aggregator write extends US1's
  `ActivityLogged` transaction, and its page reuses US1's filters and chart.
- **US3 (P1):** hardens and proves what US1 and US2 built; no new user-facing behaviour.
- **US4 (P3):** a section on US1's page, reading US2's operation.

### Within each story

- Tests first, and confirmed failing.
- Pure rules, then stores and handlers, then endpoints, then the UI, then the smoke steps.
- `aggregator/src/handler.ts` is extended in order: T012 → T020 → T034 → T045.
- The `insights.ts` smoke file is extended in order: T028 → T041 → T046 → T049 → T050.
- `PendingOperationIds` shrinks with T024 (`getMyAnalytics`) and T039 (`getTeamAnalytics`), in
  either order. The later of the two removes the empty override.

### Parallel opportunities

- **Setup:** T001, T002, T004 and T006 together.
- **Foundational tests:** T007–T010 together. **Implementation:** T011, T012 and T013 together,
  then T014.
- **US1:** tests T015–T019 together. Then three tracks side by side: the aggregator (T020 → T027),
  the service (T021, T022 → T023 → T024) and the UI (T025 → T026); T028 last.
- **US2:** tests T029–T033 together. Then the aggregator (T034), the service (T035, T036, T037 →
  T038 → T039) and the UI (T040); T041 last.
- **US3:** tests T042–T044 together, then T045 and T046.
- **Polish:** T051, T052, T053, T055 and T056 together.

---

## Parallel example: User Story 2

```bash
# All US2 tests at once:
Task: "T029 team.integration.test.ts on DynamoDB Local"
Task: "T030 TeamAggregatePolicyTests + subtraction property"  ;  Task: "T031 TeamAccessTests"
Task: "T032 TeamAnalytics, PrivacyMatrix, outage, enumeration, log privacy"
Task: "T033 manager guard, page, mapping, navigation"

# Then three implementation tracks side by side:
Task: "T034 team bucket write in the ActivityLogged transaction"
Task: "T035 TeamAggregatePolicy" + "T036 TeamAccess" + "T037 DynamoTeamAnalyticsQueries" → "T038 handler" → "T039 endpoint"
Task: "T040 /manager guard and page"
```

---

## Implementation strategy

### MVP first (User Story 1 only)

1. Phase 1 (Setup) and Phase 2 (Foundational).
2. Phase 3 (US1): the aggregator's member side, the routing rules, `getMyAnalytics`,
   `tp-trend-chart` and `/analytics`.
3. **Stop and validate:** quickstart section 2, plus `smoke insights`.

### Incremental delivery

1. Foundation → US1 (own analytics through the pipeline: the MVP).
2. + US2: team buckets, the policy, access and the team view (the slice's privacy result).
3. + US3: order independence, redelivery, dead letters and log privacy, proven.
4. + US4: "Your team" on Analytics.
5. Polish: privacy scan, load check, docs, the dispatcher boundary check and the full quickstart.

Each step leaves `dotnet test`, `npm test` and `smoke all` green.

---

## Notes

- [P] tasks touch different files and depend on no unfinished task.
- Commit only when the user asks (CLAUDE.md).
- Record any finding that changes a design decision in a new research.md R18 ("Implementation
  findings"). If it contradicts the system design, update its decision log first.
