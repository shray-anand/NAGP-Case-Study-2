---

description: "Task list for the Challenges, Leaderboards and Badges slice"
---

# Tasks: Challenges, Leaderboards and Badges

**Input**: design documents in `specs/005-challenges-leaderboards-badges/`: [plan.md](plan.md),
[spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/) and [quickstart.md](quickstart.md). The canonical contracts were written
in the plan phase:
- [`contracts/openapi/challenge.yaml`](../../contracts/openapi/challenge.yaml): the eight operations
- [`contracts/events/challenge-joined.schema.json`](../../contracts/events/challenge-joined.schema.json),
  [`challenge-progress-updated.schema.json`](../../contracts/events/challenge-progress-updated.schema.json)
  and [`badge-awarded.schema.json`](../../contracts/events/badge-awarded.schema.json)
- [`contracts/events/routing.json`](../../contracts/events/routing.json) gains its four rules in T057,
  with the processor's registration (research R11)

**Tests**: included, because the spec requires them (FR-022, FR-030, FR-031, SC-003 to SC-007) and
the constitution's quality gates need unit tests for badge rules, scoring and leaderboard
aggregation, plus contract and authorization tests. Within each phase, write the test tasks first
and confirm they fail until the implementation lands.

**Contract test**: Challenge's `ConformanceTests` already lists all eight operations in
`PendingOperationIds` (plan phase). Each task that serves an operation removes its ID, and T079
removes the override once the set is empty. `dotnet test` stays green at every checkpoint.

**Response and event shapes**: every Challenge integration test that checks a response body also
checks it with the factory's `AssertMatchesContract`. Every event a Node test captures is checked
against `envelope.schema.json` and its event schema with `validateEvent` from
`@teampulse/lambda-shared`. Every `ChallengeJoined` a .NET test captures is checked with
`EventAssertions`.

**Organization**: tasks are grouped by user story (US1–US4 in spec.md). No new pins (research R1).
Pin .NET packages only in `Directory.Packages.props`, and Node packages with exact versions in each
workspace's `package.json`.

**Field rules**: `data-model.md` is the canonical source for every column, item attribute, rule,
event field, log event and setting. Tasks cite it as `data-model.md` §N `Entity.field` instead of
repeating the constraints.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US4 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **Challenge service:** `backend/services/challenge/TeamPulse.Challenge.Api/`, called
  `Challenge.Api/` below. Its root namespace is `TeamPulse.Challenge`. If a
  `TeamPulse.Challenge.Domain.Challenges` namespace hides the `Challenge` aggregate type, as
  `TeamPulse.Habit` did for `Habit`, switch the root namespace to `TeamPulse.Challenges` and record
  it in research.md R19 and CLAUDE.md
- **Challenge tests:** `backend/services/challenge/TeamPulse.Challenge.Tests/`, called
  `Challenge.Tests/` below
- **Rules written once:** `backend/services/challenge/scoring-rules/` and
  `backend/services/challenge/badge-rules/`
- **DynamoDB library:** `backend/building-blocks/TeamPulse.BuildingBlocks.DynamoDb/`, called
  `BuildingBlocks.DynamoDb/` below
- **Tracking:** `backend/services/tracking/TeamPulse.Tracking.Api/`, called `Tracking.Api/` below
- **Shared consumer module:** `backend/lambdas/shared/`, called `shared/` below
- **Challenge processor:** `backend/lambdas/challenge-processor/`, called `challenge-processor/`
  below (`@teampulse/challenge-processor`)
- **Streak processor:** `backend/lambdas/streak-processor/`, called `streak-processor/` below
- **Dispatcher:** `infra/local/event-dispatcher/`, called `dispatcher/` below
- **Smoke checks:** `infra/local/smoke/src/`, called `smoke/` below
- **App:** `frontend/web/`. **Library:** `frontend/ui-components/`

Run `dotnet` commands from `backend/` and npm commands from the repository root. On this machine
Docker runs inside WSL: run `docker …` as
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" -- docker …`. The .NET and Node
integration tests need Docker (`DOCKER_HOST=tcp://localhost:2375`, CLAUDE.md).

Every C# file follows the CLAUDE.md conventions: XML documentation, regions in the fixed order,
one top-level type per file, explicit constructors with `private readonly` fields, the D16 layout,
and EF Core only for Postgres (LINQ, `ExecuteDelete`; no raw SQL). Node code uses erasable
TypeScript only (no enums, explicit `.ts` import extensions). App code uses Svelte 5 runes and
imports through `#lib/*` with explicit extensions.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: the new .NET library and Node workspace, the project references, and the local
resources and settings that the service, the processor and the dispatcher need (research R5, R11,
R13, R17).

- [ ] T001 Create the `TeamPulse.BuildingBlocks.DynamoDb` project (research R13, D24):
  - `BuildingBlocks.DynamoDb/TeamPulse.BuildingBlocks.DynamoDb.csproj` with `Microsoft.NET.Sdk`,
    a `FrameworkReference` to `Microsoft.AspNetCore.App` (for hosted services and options), and a
    `PackageReference` to `AWSSDK.DynamoDBv2`. No EF Core and no reference to
    `TeamPulse.BuildingBlocks.Persistence`.
  - Add it to `backend/TeamPulse.slnx`, and reference it from
    `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/TeamPulse.BuildingBlocks.Tests.csproj`.
  - Confirm with `dotnet build` that `AWSSDK.Core` still resolves to one version.
- [ ] T002 [P] Prepare the Challenge projects (research R2, R13):
  - In `Challenge.Api/TeamPulse.Challenge.Api.csproj`, reference
    `TeamPulse.BuildingBlocks.Persistence` and `TeamPulse.BuildingBlocks.DynamoDb` (T001), and the
    EF Core, Npgsql and `Microsoft.EntityFrameworkCore.Relational` packages exactly as
    `TeamPulse.Habit.Api.csproj` does, including `Microsoft.EntityFrameworkCore.Design` with
    `PrivateAssets`.
  - Check that `Challenge.Tests/TeamPulse.Challenge.Tests.csproj` reaches the Postgres and
    DynamoDB fixtures through `TeamPulse.BuildingBlocks.Testing`, as Tracking's does.
- [ ] T003 [P] Create the `@teampulse/challenge-processor` workspace (research R6):
  - Add `backend/lambdas/challenge-processor` to `workspaces` in the root `package.json`.
  - `challenge-processor/package.json`: name `@teampulse/challenge-processor`, `type: module`,
    `exports` → `./src/handler.ts`, scripts `test` (`node --test "test/**/*.test.ts"`) and `lint`
    (`tsc --noEmit -p tsconfig.json`), modelled on `streak-processor/package.json`.
    - Dependencies: `@teampulse/lambda-shared` (workspace), `@aws-sdk/lib-dynamodb` `3.1169.0`.
    - Dev dependencies: `testcontainers` `12.2.1`, `@types/node` as in `streak-processor`.
  - `challenge-processor/tsconfig.json` like `streak-processor/tsconfig.json`, with
    `resolveJsonModule`, and with `../../services/challenge/badge-rules` and
    `../../services/challenge/scoring-rules` reachable for JSON imports.
  - Run `npm install` to update `package-lock.json`. Check that `npm run lint` and `npm test`
    reach the workspace, with a placeholder `src/handler.ts` and one trivial test.
- [ ] T004 Prepare the dispatcher's package and image for the second function (research R11), after T003:
  - Add `@teampulse/challenge-processor` (workspace) to `dispatcher/package.json`, then
    `npm install`.
  - In `dispatcher/Dockerfile`, copy `backend/lambdas/challenge-processor/package.json` before
    `npm ci`, then `backend/lambdas/challenge-processor/src/` and
    `backend/services/challenge/badge-rules/` (which the processor imports at run time) beside
    the existing copies.
  - Confirm that the image builds (`docker compose build event-dispatcher`).
- [ ] T005 [P] Add the local resource definitions (research R5, R11):
  - `infra/local/dynamodb/tables.json`: a second `CreateTable` input for `challenge-progress`,
    keys `pk` (HASH, S) and `sk` (RANGE, S), `PAY_PER_REQUEST`, `"timeToLiveAttribute":
    "expiresAt"` (`data-model.md` §5 `DayStatus.expiresAt`, §9 `ProcessedEvent`).
  - `infra/local/elasticmq/elasticmq.conf`: a `challenge-processor-dlq {}` queue beside
    `streak-processor-dlq`.
- [ ] T006 Configure the stack in `compose.yaml` and `.env.example` with the settings in `data-model.md` §17 `ConfigurationSetting.name` (depends on T004, T005):
  - **`challenge`:** `Database__Host`, `Database__Name`, `Database__Username`,
    `Database__SslMode` (the password stays the `secrets-init` file), `Events__ServiceUrl`,
    `AWS_REGION`, `Progress__ServiceUrl` and `Progress__TimeoutMs`. `depends_on` `postgres` and
    `secrets-init` exactly as `habit` does. No dependency on DynamoDB Local (research R17).
  - **`event-dispatcher`:** `CHALLENGE_PROCESSOR_TABLE_NAME` and
    `CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL`. Memory stays at `192M` until T085 measures it.
  - **`.env.example`:** document `CHALLENGES_LOAD_MEMBERS` (default 10) and `Progress__TimeoutMs`.
- [ ] T007 [P] Generate the app's Challenge types: append `openapi-typescript ../../contracts/openapi/challenge.yaml -o src/lib/api/generated/challenge.d.ts` to the `generate` script in `frontend/web/package.json`, and check that `npm run build -w @teampulse/web` produces the file (git-ignored like the others).

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: the plumbing every story uses (research R7, R8, R12, R13):
- the scoring and badge rules, written once
- the consumer module's empty-result change
- `TeamPulse.BuildingBlocks.DynamoDb`, with Tracking moved onto it
- the Challenge service's domain base types, database context, outbox and wiring
- the Challenge test factory

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [ ] T008 [P] Write the scoring rules once (FR-008, FR-009, research R7):
  - `backend/services/challenge/scoring-rules/README.md` states the rules in `data-model.md` §10
    `ScoringRules` (counting window, counted day), §5's done-day rule over `DayStatus.status`,
    §6 `MemberProgress.countedDays` and `MemberProgress.percentComplete`, and §7's update rule
    for `TeamStanding.score`, `TeamStanding.cappedDays`, `TeamStanding.participants` and
    `TeamStanding.percentComplete`.
  - `backend/services/challenge/scoring-rules/cases.json` holds every case in §10's minimum list,
    in §10's case format, with expectations worked out by hand. Include the quickstart's
    "16%" team (one counted day, three participants, target 2).
- [ ] T009 [P] Write the badge catalog and its rules once (FR-022, FR-023, research R8):
  - `backend/services/challenge/badge-rules/badges.json`: the five badges of `data-model.md` §11
    in display order, each with `Badge.id`, `Badge.name`, `Badge.description` and
    `BadgeRule.kind` (with `days` for `longestStreakAtLeast`). Descriptions say what each one asks
    for in member-facing words.
  - `backend/services/challenge/badge-rules/README.md`: the four rule kinds, when each is
    evaluated (§11's "Evaluated on" column), the award rule (reached or passed, at most once,
    never withdrawn) and §8 `BadgeAward.awardedOn`.
  - `backend/services/challenge/badge-rules/cases.json`, in §11's case format: a first done day,
    a first missed day (no award), a streak jump from 5 to 9, 30 days, a repeat of each trigger,
    a correction after an award, `HabitCompleted` twice, and a target reached.
- [ ] T010 [P] Write the consumer module's empty-result tests ([contracts/consumer-module.md](contracts/consumer-module.md), research R12):
  - `shared/test/consumer.test.ts`:
    - A `process` returning no `writes` and no `publish` sends no `TransactWriteItems`, writes
      no processed-event record, publishes nothing, logs `event_processed` with the returned
      `outcome` (`stale` or `unchanged`) and `published: 0`, and resolves.
    - A redelivery of that event runs `process` again and is still empty.
    - A result with writes still commits them with the record, as before.
  - `streak-processor/test/corrections.integration.test.ts` (and any other stale-event
    assertion in `streak-processor/test/`): a stale change now leaves no
    `PROCESSED#streak-processor#…` item.
- [ ] T011 [P] Write the DynamoDB library's tests in `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/DynamoDb/` (research R13):
  - `DynamoStoreOptionsValidatorTests.cs`: table name required; `ServiceUrl` absent or an
    absolute `http(s)` URL; `TimeoutMs` 200–10000 (`data-model.md` §17
    `ConfigurationSetting.name` `Progress__TimeoutMs`, and Tracking's `Streaks__TimeoutMs`).
  - `DynamoStoreClientTests.cs`: with `ServiceUrl` set, the client uses that endpoint and the
    placeholder credentials `local`/`local`; without it, the region and the default chain.
  - `DynamoStoreFailureTests.cs`: a timeout, an unreachable host, `ResourceNotFoundException`
    and any other SDK error map to `timeout`, `unreachable`, `missing_table` and `error`
    (`data-model.md` §16 `LogEvent` `progress_read_failed`).
  - `DynamoStoreWarmupTests.cs`: one read at start-up in the background, failures logged and
    swallowed, safe to stop twice (slice 5's warm-up findings).
  - `AddTeamPulseDynamoStoreTests.cs`: two stores registered under different section names
    resolve to their own options and clients.
  - Move the generic parts of `Tracking.Tests/Unit/DynamoStreakQueriesErrorTests.cs` and
    `Tracking.Tests/Unit/StreakStoreWarmupTests.cs` here; keep only Tracking-specific mapping
    tests in Tracking.
- [ ] T012 [P] Add the Challenge test factory in `Challenge.Tests/Integration/`:
  - `ChallengeFactory.cs`, modelled on `Tracking.Tests/Integration/TrackingFactory.cs`: one
    `PostgresContainerFixture` database and one `DynamoDbContainerFixture` table (same `pk`/`sk`
    schema as `challenge-progress`) per test class, `RecordingEventBus` for the outbox, a
    controllable `TimeProvider` (`FixedTimeProvider` or `AdvancingTimeProvider`) so tests can
    move the service's UTC date, `Progress__ServiceUrl` pointed at the fixture, and
    `AssertMatchesContract` against `challenge.yaml`.
  - `TestMember.cs` and `TestMembers.cs`: employee, manager and administrator tokens on two
    teams, with `TestTokens`, as in Habit's tests.
  - A seeding helper that writes `data-model.md` §6 `MemberProgress`, §7 `TeamStanding` and §8
    `BadgeAward` items in their exact attribute formats.

### Implementation for the foundation

- [ ] T013 Implement the empty result in `shared/src/consumer.ts`, and add `'unchanged'` to `ProcessingOutcome` (`data-model.md` §9 `ProcessedEvent.outcome`). Update `streak-processor/src/handler.ts` so a stale change returns `{ writes: [], publish: [], outcome: 'stale' }`. Make T010 pass, and keep every existing `shared` and `streak-processor` test green.
- [ ] T014 Implement `BuildingBlocks.DynamoDb/` (research R13), and make T011 pass:
  - `DynamoStoreOptions.cs` (table name, `ServiceUrl`, region, `TimeoutMs` with default 2000) and
    `DynamoStoreOptionsValidator.cs`.
  - `DynamoStoreClient.cs`: the client factory (`ServiceURL` with `BasicAWSCredentials("local",
    "local")` when `ServiceUrl` is set, otherwise the region and the default chain).
  - `DynamoStoreWarmup.cs`: a `BackgroundService`, as Tracking's final version.
  - `DynamoStoreFailure.cs`: classifies an exception into the four kinds.
  - `DynamoStoreServiceCollectionExtensions.cs`: `AddTeamPulseDynamoStore<TMarker>(sectionName)`,
    which binds and validates the options (region falling back to `AWS_REGION`), registers one
    keyed client per marker, and the warm-up.
- [ ] T015 Move Tracking onto the library (research R13, depends on T014):
  - Reference `TeamPulse.BuildingBlocks.DynamoDb` from `Tracking.Api`.
  - Replace `Tracking.Api/Infrastructure/Streaks/StreaksOptions.cs`,
    `StreaksOptionsValidator.cs`, `StreakStoreClient.cs` and `StreakStoreWarmup.cs` with
    `AddTeamPulseDynamoStore<…>("Streaks")` in `Tracking.Api/Infrastructure/InfrastructureSetup.cs`.
    Keep `DynamoStreakQueries.cs`, using the keyed client and `DynamoStoreFailure`.
  - `Streaks__*` settings keep their names and defaults (`data-model.md` §17). Every Tracking test
    stays green unchanged apart from T011's moves.
- [ ] T016 [P] Add the Challenge domain base types in `Challenge.Api/Domain/Common/`: `AggregateRoot.cs`, `DomainException.cs`, `DomainRule.cs`, `IDomainEvent.cs` and `Text.cs`, modelled on Habit's, and `Challenge.Api/Domain/Challenges/ActivityType.cs` with slice 4's activity types (`data-model.md` §1 `Challenge.activity_type`).
- [ ] T017 Add the Challenge service's persistence and wiring (depends on T002, T016):
  - `Challenge.Api/Infrastructure/Persistence/ChallengeDbContext.cs` with
    `AddTeamPulseOutbox()` (`data-model.md` §3 `OutboxMessage`), `ChallengeUnitOfWork.cs` and
    `ChallengeDbContextDesignTimeFactory.cs`, as in Habit. The entity sets come in T026.
  - `Challenge.Api/Application/Abstractions/IChallengeUnitOfWork.cs`.
  - `Challenge.Api/Application/ApplicationSetup.cs`, `Challenge.Api/Application/ChallengeLog.cs`
    (empty partial class for the §16 `LogEvent` entries each story adds),
    `Challenge.Api/Infrastructure/InfrastructureSetup.cs` (database options from `Database__*`,
    migrations at startup, outbox publisher from `Events__ServiceUrl`),
    `Challenge.Api/Api/ApiResults.cs` and `Challenge.Api/Api/ChallengeEndpoints.cs` (an empty
    route group under `/api/challenges` requiring a session).
  - Wire all of them in `Challenge.Api/Program.cs`. `HealthTests` and `ConformanceTests` stay
    green.

**Checkpoint**: the shared module and the DynamoDB library pass their tests, Tracking works
unchanged on the library, and the Challenge service starts with its database and outbox. `dotnet
test` and `npm test` are green.

---

## Phase 3: User Story 1 - Administrator sets up a challenge (Priority: P1) 🎯 MVP

**Goal**: administrators create challenges and delete those nobody has joined. Every signed-in
user sees them, with a status derived from the calendar.

**Independent Test**: as the initial administrator, create a challenge starting today and one
starting next week. Both appear in a member's list, as active and upcoming. A member's or
manager's session gets `403` on create and delete. Invalid input (end before start, start in the
past, more than 90 days, target larger than the number of days) gives `400` with each field named.
An empty challenge can be deleted; one with a participant (seeded) can't.

### Tests for User Story 1

- [ ] T018 [P] [US1] Write `Challenge.Tests/Unit/ChallengeTests.cs` and `Challenge.Tests/Unit/ChallengeFieldRulesTests.cs`:
  - `Challenge.Create` accepts and refuses exactly at the boundaries of `data-model.md` §1
    `Challenge.name`, `Challenge.description` (empty after trimming → `null`),
    `Challenge.start_date`, `Challenge.end_date` and `Challenge.target`, each with its
    `DomainRule`.
  - `StatusOn(today)` on the day before the start, the start, the end and the day after.
  - `LastDayToJoin` and `DayCount`, including target 1 and target = days.
  - `EnsureDeletable(true)` throws; `EnsureDeletable(false)` doesn't.
  - The field rules give §13's messages for `FieldRule.today` (`utcToday − 1` to `utcToday + 1`
    with an injected `TimeProvider`), `FieldRule.name`, `FieldRule.description`,
    `FieldRule.activityType`, `FieldRule.startDate`, `FieldRule.endDate`, `FieldRule.target`,
    `FieldRule.status`, `FieldRule.from`, `FieldRule.to`, `FieldRule.page` and
    `FieldRule.pageSize`.
- [ ] T019 [P] [US1] Write `Challenge.Tests/Integration/ChallengeEndpointTests.cs` with T012's factory (research R4):
  - **`createChallenge`:** `201` with every field, `status`, `lastDayToJoin`, `joined: false` and
    `canJoin`; `created_by` never appears. Each invalid field gives `400` with
    `errors.<field>`. A missing or out-of-range `today` gives `errors.today`.
  - **`listChallenges`:** the `status` filter (repeated), `activityType`, `from`/`to` overlap,
    `joined=true` (with an enrollment row seeded through the context), the order (active, then
    upcoming, then ended; then start date, then `id`), paging and `total`. Move the service's UTC
    date with the factory's `TimeProvider` to produce ended challenges.
  - **`getChallenge`:** the same fields; `404` for an unknown ID and for a non-UUID route.
  - **`deleteChallenge`:** `204` and gone from every list; `404` for an unknown ID; `409`
    `HasParticipants` when an enrollment row exists (seeded through the context).
  - **Logs:** `challenge_created`, `challenge_deleted` and `challenge_delete_refused` with the
    `data-model.md` §16 `LogEvent.fields`.
  - **Shapes:** every body passes `AssertMatchesContract`.
- [ ] T020 [P] [US1] Write `Challenge.Tests/Integration/EndpointEnumerationTests.cs` and `Challenge.Tests/Integration/ActivityTypeListTests.cs`:
  - Every mapped endpoint needs a session (`401` without one). Create and delete give `403` to
    employee and manager tokens, through the service directly, and nothing is created or deleted
    (FR-001, FR-031, SC-005).
  - The service's `ActivityType` values equal `habit.yaml`'s `ActivityType`, `challenge.yaml`'s
    `ActivityType` and `challenge-joined.schema.json`'s `activityType` enum (research R10).
- [ ] T021 [P] [US1] Write the app tests:
  - `frontend/web/src/tests/challenge-api-client.test.ts`: `challengeApi.list` (repeated
    `status`, `today`), `create` (`today` query, body), `get` and `remove`, per
    [contracts/web-routes.md](contracts/web-routes.md) "API client".
  - `frontend/web/src/tests/admin-challenges.test.ts`: the create form shows each `400`
    `errors.<field>` under its field; a created challenge appears in the list; delete asks for
    confirmation, removes the row on `204`, and shows "People have joined this challenge, so it
    can't be deleted." in the row on `409` (`data-model.md` §18 `AppChallengeState`).
  - Extend `frontend/web/src/tests/guards.test.ts`: `/admin/challenges` is refused to employees
    and managers like the rest of `/admin`.

### Implementation for User Story 1

- [ ] T022 [P] [US1] Add the Challenge aggregate in `Challenge.Api/Domain/Challenges/` (research R2, R3):
  - `ChallengeName.cs`, `ChallengeDescription.cs`, `ChallengeWindow.cs` (start, end, target,
    `DayCount`, `LastDayToJoin`) and `ChallengeStatus.cs`.
  - `Challenge.cs`: `Create(...)` with the rules of `data-model.md` §1 `Challenge.name`,
    `Challenge.description`, `Challenge.activity_type`, `Challenge.start_date`,
    `Challenge.end_date` and `Challenge.target` against the validated `today`; `StatusOn(today)`;
    `EnsureDeletable(hasParticipants)`. No update method.
  - `IChallengeRepository.cs`.
  - Make the aggregate part of T018 pass.
- [ ] T023 [P] [US1] Add the Enrollment entity's persisted shape in `Challenge.Api/Domain/Enrollments/Enrollment.cs`: the properties of `data-model.md` §2 `Enrollment.id`, `Enrollment.challenge_id`, `Enrollment.user_id`, `Enrollment.team_id`, `Enrollment.joined_on` and `Enrollment.joined_at`, with an EF constructor only. It lands in US1 because the delete rule and its race guard need the table; `Join` comes in T037.
- [ ] T024 [P] [US1] Add `Challenge.Api/Application/Validation/ChallengeFieldRules.cs` with every rule of `data-model.md` §13 `FieldRule` used by US1's operations (`FieldRule.today`, `FieldRule.name`, `FieldRule.description`, `FieldRule.activityType`, `FieldRule.startDate`, `FieldRule.endDate`, `FieldRule.target`, `FieldRule.status`, `FieldRule.from`, `FieldRule.to`, `FieldRule.joined`, `FieldRule.page`, `FieldRule.pageSize`), reusing slice 5's one-day tolerance for `today`. Make the field-rule part of T018 pass.
- [ ] T025 [US1] Add the application layer for challenges (depends on T022, T024):
  - `Challenge.Api/Application/Abstractions/IChallengeQueries.cs` (list with filters and the
    caller's `joined` flag, get one with `joined`, has participants).
  - `Challenge.Api/Application/Challenges/Models/`: `ChallengeModel.cs` (with `status`,
    `lastDayToJoin`, `joined`, `canJoin`), `ChallengeListFilter.cs`, `ChallengeCaller.cs`.
  - `Challenge.Api/Application/Challenges/Commands/`: `CreateChallengeCommand.cs` +
    `CreateChallengeHandler.cs` (administrator only, `403` otherwise) and
    `DeleteChallengeCommand.cs` + `DeleteChallengeHandler.cs` (administrator only;
    `EnsureDeletable` first, then `ExecuteDeleteAsync`; a foreign-key violation from a racing
    join → `409`, research R2).
  - `Challenge.Api/Application/Challenges/Queries/`: `GetChallengeQuery.cs` +
    `GetChallengeHandler.cs`, `ListChallengesQuery.cs` + `ListChallengesHandler.cs`.
  - `challenge_created`, `challenge_deleted` and `challenge_delete_refused` in
    `Challenge.Api/Application/ChallengeLog.cs` (`data-model.md` §16 `LogEvent`).
  - Register the handlers in `ApplicationSetup.cs`.
- [ ] T026 [US1] Add the relational model and queries (depends on T023, T025):
  - `Challenge.Api/Infrastructure/Persistence/Configurations/ChallengeConfiguration.cs`: table
    `challenges` with the columns, types and CHECK constraints of `data-model.md` §1
    (`Challenge.id`, `Challenge.name`, `Challenge.description`, `Challenge.activity_type`,
    `Challenge.start_date`, `Challenge.end_date`, `Challenge.target`, `Challenge.created_by`,
    `Challenge.created_at`) and the indexes `(start_date, id)` and `(end_date)`.
  - `EnrollmentConfiguration.cs`: table `enrollments` per §2 (`Enrollment.challenge_id` with
    `ON DELETE RESTRICT`, `UNIQUE (challenge_id, user_id)`, index `(user_id, challenge_id)`).
  - The entity sets in `ChallengeDbContext.cs`, and the migration `InitialCreate` (`dotnet ef
    migrations add InitialCreate --project services/challenge/TeamPulse.Challenge.Api
    --output-dir Infrastructure/Persistence/Migrations`). `dotnet ef migrations
    has-pending-model-changes --project services/challenge/TeamPulse.Challenge.Api` reports none.
  - `Challenge.Api/Infrastructure/Repositories/ChallengeRepository.cs` and
    `Challenge.Api/Infrastructure/Queries/ChallengeQueries.cs`: LINQ only. Status filters use
    §1's comparisons against `today` in SQL; the date range filter is an overlap; `joined` comes
    from the caller's enrollments.
- [ ] T027 [US1] Add `Challenge.Api/Api/Challenges/ChallengeManagementEndpoints.cs`, mapped from T017's `Challenge.Api/Api/ChallengeEndpoints.cs` (as Habit maps `OwnHabitEndpoints` from `HabitEndpoints`), and `Challenge.Api/Api/Challenges/Contracts/` (`CreateChallengeRequest.cs`, `ChallengeResponse.cs`, `ChallengePageResponse.cs`):
  - `listChallenges`, `createChallenge`, `getChallenge` and `deleteChallenge`, with the
    `{challengeId:guid}` constraint (`data-model.md` §13 `FieldRule.challengeId`), `ApiResults`
    and `FailureResults`, and OpenAPI metadata
    matching `challenge.yaml` (operation IDs, `Today`, `403`, `409` `HasParticipants`).
  - Remove the four IDs from `PendingOperationIds` in `Challenge.Tests/ConformanceTests.cs`.
  - Make T019 and T020 pass.
- [ ] T028 [P] [US1] Add `challengeApi.list`, `create`, `get` and `remove` to `frontend/web/src/lib/api/client.ts` with the generated types, per [contracts/web-routes.md](contracts/web-routes.md). Make the client part of T021 pass.
- [ ] T029 [US1] Add `frontend/web/src/routes/(app)/admin/challenges/+page.svelte` (the create form with `FormField`s, the list of all statuses, delete per row), and a "Challenges" link on `frontend/web/src/routes/(app)/admin/+page.svelte` beside Teams and Users (`data-model.md` §18 `AppChallengeState`, depends on T028). Make T021 pass.
- [ ] T030 [US1] Start the `challenges` smoke check, and register it in `CHECK_NAMES` in `smoke/registry.ts` (research R16):
  - `smoke/challenge-client.ts`: create, list, get, delete, join, progress, leaderboard and
    badges calls, each returning the status, the body and the `X-Correlation-ID`.
  - `smoke/checks/challenges.ts`: as the initial administrator, create an exercise challenge
    starting today with target 1 (the one T043, T065 and T080 use, research R16) and one starting
    in 7 days; a member's list shows them as active and
    upcoming; a member gets `403` on create; an end before the start gives `400` with
    `errors.endDate`; an empty challenge can be deleted and then gives `404`.

**Checkpoint**: User Story 1 works end to end. Administrators manage challenges, and everyone
sees them with the right status.

---

## Phase 4: User Story 2 - Member finds and joins a challenge (Priority: P1)

**Goal**: members filter the challenge list and join a challenge as a member of their team. The
join is recorded once, and `ChallengeJoined` goes through the outbox.

**Independent Test**: as a member, change the status, activity type and date filters: the list
and the address follow each change without a reload. Join an active challenge: it shows as
joined, joining again changes nothing, and a `ChallengeJoined` under the request's correlation ID
reached the bus. A challenge past its last day to join can't be joined.

### Tests for User Story 2

- [ ] T031 [P] [US2] Write `Challenge.Tests/Unit/EnrollmentTests.cs`: `Enrollment.Join` succeeds on `LastDayToJoin` and before, for upcoming and active challenges; refuses the day after, and every ended challenge, with the `JoinClosed` rule; stores `data-model.md` §2 `Enrollment.joined_on` from `today` and `Enrollment.team_id` from the caller; raises `MemberJoined` with every field `ChallengeJoined` needs.
- [ ] T032 [P] [US2] Write `Challenge.Tests/Integration/JoinChallengeTests.cs` and `Challenge.Tests/Integration/OutboxTests.cs` (FR-005, FR-006, research R2):
  - **Join:** `201` with the `Enrollment` shape; a second join `200` with the same body and no
    second row or event; `404` for an unknown challenge; `409` `JoinClosed` with the §2 message
    after the service's date moves past `LastDayToJoin`; `400` for a bad `today`.
  - **Afterwards:** `getChallenge` and `listChallenges` show `joined: true` and `canJoin: false`
    for the caller only; another member still sees `joined: false`.
  - **Outbox:** the enrollment and its `ChallengeJoined` commit together (a failed save leaves
    neither). The recorded event passes `EventAssertions` against `challenge-joined.schema.json`,
    carries `data-model.md` §14 `IntegrationEvent` `ChallengeJoined` fields from §2
    (`Enrollment.joined_on` as `joinedOn`), the request's correlation ID, and no name or
    description.
  - **Logs:** `challenge_joined` and `challenge_join_refused` with `reason` (§16 `LogEvent`).
- [ ] T033 [P] [US2] Write `Challenge.Tests/Integration/JoinDeleteRaceTests.cs` (FR-003, clarification Q4): run a first join and a delete of the same empty challenge concurrently, at least 50 times with fresh challenges. Every run ends with exactly one success: either `204` + `404`, or `201` + `409`, and never an enrollment without its challenge.
- [ ] T034 [P] [US2] Extend `Challenge.Tests/Integration/EndpointEnumerationTests.cs` for `joinChallenge`, and write `Challenge.Tests/Integration/LogPrivacyTests.cs` (FR-032, SC-007): with `SensitiveValueScan`, no captured log entry from create, list, get, join or delete contains a challenge name, a description or a token.
- [ ] T035 [P] [US2] Write the app tests:
  - Extend `frontend/web/src/tests/url-filters.test.ts`: `readChallengeFilters` and
    `writeChallengeFilters` round-trip every combination; unknown values are dropped; no
    `status` means `DEFAULT_CHALLENGE_STATUSES`.
  - `frontend/web/src/tests/challenges-list.test.ts`: each filter change updates the URL with
    `replace`, re-reads after the 250 ms debounce, drops a stale response, shows each row's
    fields and "Joined", and the empty and error states ([contracts/web-routes.md](contracts/web-routes.md)
    "States on each page").
  - `frontend/web/src/tests/challenge-detail.test.ts`: the join flow (`201` and `200` → "You're
    taking part"; `409` → the problem's detail and no button; `404` → not found), the last day
    to join, and the "No habit of yours counts toward this yet" link to
    `/habits/new?activityType=…` when the member has no active habit of the type.
  - Extend `frontend/web/src/tests/navigation.test.ts`: "Challenges" after "Habits" for every
    role.
  - Extend `frontend/web/src/tests/challenge-api-client.test.ts` for `join` (`created` from
    `201` versus `200`).

### Implementation for User Story 2

- [ ] T036 [P] [US2] Add `Challenge.Api/Domain/Enrollments/Events/MemberJoined.cs` and `Challenge.Api/Domain/Enrollments/IEnrollmentRepository.cs`, and `Challenge.Api/Infrastructure/Repositories/EnrollmentRepository.cs`.
- [ ] T037 [US2] Add `Enrollment.Join(challenge, caller, today)` to `Challenge.Api/Domain/Enrollments/Enrollment.cs` per `data-model.md` §2's joining table, raising `MemberJoined` through `AggregateRoot` (depends on T036). Make T031 pass.
- [ ] T038 [US2] Add the join use case (depends on T037):
  - `Challenge.Api/Application/IntegrationEvents/ChallengeJoinedData.cs` and
    `IntegrationEventMapper.cs`: `data-model.md` §14 `IntegrationEvent` `ChallengeJoined`
    (`challengeId`, `userId`, `teamId`, `activityType`, `startDate`, `endDate`, `target`,
    `joinedOn`), source `teampulse.challenge`, written to the outbox in the join's transaction.
  - `Challenge.Api/Application/Enrollments/Commands/JoinChallengeCommand.cs` and
    `JoinChallengeHandler.cs`: the unique violation on `(challenge_id, user_id)` → `200` with the
    existing enrollment; the foreign-key violation from a racing delete → `404`.
  - `Challenge.Api/Application/Enrollments/Models/EnrollmentModel.cs`.
  - `challenge_joined` and `challenge_join_refused` in `ChallengeLog.cs` (§16).
- [ ] T039 [US2] Add `Challenge.Api/Api/Enrollments/EnrollmentEndpoints.cs` and `Challenge.Api/Api/Enrollments/Contracts/EnrollmentResponse.cs`: `PUT /api/challenges/{challengeId:guid}/enrollment` (`joinChallenge`), `201` or `200`, `409` `JoinClosed`, metadata matching `challenge.yaml`. Remove `joinChallenge` from `PendingOperationIds`. Make T032–T034 pass.
- [ ] T040 [P] [US2] Add `challengeApi.join` to `frontend/web/src/lib/api/client.ts`, the challenge filter helpers (`CHALLENGE_STATUSES`, `DEFAULT_CHALLENGE_STATUSES`, `readChallengeFilters`, `writeChallengeFilters`) to `frontend/web/src/lib/url-filters.ts`, and "Challenges" to `frontend/web/src/lib/navigation.ts`.
- [ ] T041 [US2] Add `frontend/web/src/routes/(app)/challenges/+page.svelte` with `data-model.md` §18 `AppChallengeState.filters` as `$state` mirrored into the URL with `goto(…, { replace: true, keepFocus: true, noScroll: true })`, `AppChallengeState.page`, and `AppChallengeState.listState`; a 250 ms debounce, stale responses dropped, and the list states (depends on T040).
- [ ] T042 [US2] Add `frontend/web/src/routes/(app)/challenges/[challengeId]/+page.svelte` with the details, the last day to join, the join button and its outcomes (`data-model.md` §18 `AppChallengeState.challenge` and `AppChallengeState.joining`, which disables the button while a join is in flight), and the no-habit hint (from the member's habits, `habitApi`). Make `frontend/web/src/routes/(app)/habits/new/+page.svelte` preselect `activityType` from the query string. Make T035 pass.
- [ ] T043 [US2] Extend `smoke/checks/challenges.ts` (quickstart section 3):
  - Create two teams and four members: three in one team and one in the other (as `streaks.ts`
    creates its member).
  - Each member joins the active challenge (`201`). One joins again (`200`, same body).
  - Find each `ChallengeJoined` in `/_local/events` under its `PUT`'s `X-Correlation-ID`, and
    validate it against `challenge-joined.schema.json`.
  - As the administrator, deleting the joined challenge gives `409`.

**Checkpoint**: User Stories 1 and 2 work. Members find and join challenges; nothing is scored
yet.

---

## Phase 5: User Story 3 - Progress counts and the team leaderboard (Priority: P1)

**Goal**: `challenge-processor` turns joins and logged days into each member's progress and their
team's standing. Members see their own progress and every team's standing; teams below 3
participants show no figures to anyone.

**Independent Test**: with three members of one team and one of another enrolled, mark a day as
done through the app. Within a few seconds the member's progress, the leaderboard and a
`ChallengeProgressUpdated` under the request's correlation ID agree. The one-member team is
unranked with no figures. No read, for any role, returns another person's progress. Delivering the
events again, shuffled and repeated, changes nothing and publishes nothing.

### Tests for User Story 3

- [ ] T044 [P] [US3] Write `challenge-processor/test/scoring.test.ts`: for every member case in `backend/services/challenge/scoring-rules/cases.json`, `countedDates` returns the expected `countedDates`, `countedDays` and `percentComplete`; for every team case, the standing functions return the expected `participants`, `score`, `cappedDays` and `percentComplete` (`data-model.md` §10 `ScoringRules`).
- [ ] T045 [P] [US3] Write `challenge-processor/test/handler.integration.test.ts` against DynamoDB Local (`testcontainers`, one table per file created from `infra/local/dynamodb/tables.json`'s `challenge-progress` entry), with a fake EventBridge client:
  - **A member not in any challenge logs a day:** only `data-model.md` §4 `MemberLock.version`
    and the §5 item with `DayStatus.status`, `DayStatus.changedAt`, `DayStatus.eventId` and
    `DayStatus.expiresAt` (date + 10 days) are written; nothing is published.
  - **Join after a same-day log:** the day counts (clarification Q2). The §6 item has every
    attribute (`MemberProgress.challengeId`, `MemberProgress.teamId`,
    `MemberProgress.activityType`, `MemberProgress.startDate`, `MemberProgress.endDate`,
    `MemberProgress.joinedOn`, `MemberProgress.target`, `MemberProgress.countedDates`,
    `MemberProgress.countedDays`, `MemberProgress.percentComplete`, `MemberProgress.version`,
    `MemberProgress.updatedAt`) and the §7 item every attribute (`TeamStanding.target`,
    `TeamStanding.participants`, `TeamStanding.score`, `TeamStanding.cappedDays`,
    `TeamStanding.percentComplete`, `TeamStanding.version`, `TeamStanding.updatedAt`).
  - **Log after join**, **two habits done on one day** (counts once), **one of two corrected to
    missed** (still counts), **the only one corrected** (stops counting), **another activity
    type**, **a day before `joinedOn`** and **after `endDate`** (don't count), **two overlapping
    challenges of one type** (one day counts in both), **overshooting the target** (`score`
    grows, `cappedDays` doesn't), and `MemberProgress.reachedTargetOn` set once.
  - **Events:** one `ChallengeProgressUpdated` per changed standing, passing `validateEvent`
    against `challenge-progress-updated.schema.json`, with §14 `IntegrationEvent` fields taken
    from the new §7 item and the incoming `correlationId`. No event when nothing changed, and
    then outcome `unchanged` with nothing written (research R12).
  - **`StreakUpdated` and `HabitCompleted`** are accepted and return `unchanged` with nothing
    written (until US4).
  - **Malformed or unknown events** (spec edge case): a `ChallengeJoined` with invalid `data`,
    and an `ActivityLogged` with `schemaVersion` 2, reach no `process`; each produces one
    `InvalidEvent` dead letter on `CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL`, and the handler
    resolves, so nothing is retried.
  - **Progress store unavailable** (spec edge case): with the table missing, the handler
    rejects, so the platform retries.
  - **Logs** (FR-032, SC-007): no captured entry contains event `data` values, an activity type,
    a habit ID next to a status, or a counted-day number or percentage (`data-model.md` §16
    `LogEvent`).
  - **Trace** (FR-033): each published envelope's `traceparent` carries the incoming trace ID.
- [ ] T046 [P] [US3] Write `challenge-processor/test/redelivery.integration.test.ts` (SC-004, FR-010, research R6, R14):
  - **Every event delivered twice:** zero changed items and zero additional events.
  - **A crash before publish:** make the fake bus fail `PutEvents` once. The next delivery
    publishes the stored events with the same `eventId`s, and no item changes.
  - **Concurrent logs by three members of one team:** the standing is exact, and
    `consumer_conflict_retry` was logged.
  - **A member's join and log at the same instant:** run concurrently many times; the day is
    never lost (the member lock).
  - **Transaction size** (research R6): an `ActivityLogged` writes the lock, the day, two items
    per matching challenge, up to two badges and the processed record, so `2n + 5` items at
    worst. Test the worst case: a new member's first done day in `n` overlapping challenges of
    one type, all with target 1, so `first-step` and `challenge-finisher` are both awarded. With
    `n = 47` (99 items) it commits; with `n = 48` (101 items) the handler rejects. Until US4
    awards badges, assert `n = 48` commits (99 items) and `n = 49` rejects, and switch the
    figures in T074.
- [ ] T047 [P] [US3] Write `challenge-processor/test/ordering.property.test.ts` (SC-003): random members on two teams, enrollments (including joins before, on and after logged days) and day histories with corrections, from a seeded generator (`CHALLENGE_PROPERTY_SEED` reruns one seed). Deliver each history in at least 100 shuffled orders with random repeats against DynamoDB Local. Every final §6 `MemberProgress.countedDates` and §7 `TeamStanding.score`, `TeamStanding.cappedDays`, `TeamStanding.participants` and `TeamStanding.percentComplete` equal those computed with `scoring.ts` from the final statuses (§5's replacement rule).
- [ ] T048 [P] [US3] Write `Challenge.Tests/Unit/LeaderboardTests.cs` (FR-015, FR-016, FR-018, SC-006): `data-model.md` §12 `Leaderboard.MinimumGroupSize` at 2 and 3 participants (suppressed fields all `null`, `ranked: false`), competition ranking with ties (1, 1, 3) by `Leaderboard.rank`, the order (ranked, then unranked, by `teamId`), `Leaderboard.results` on each boundary day (`notStarted`, `live`, `provisional` at `endDate + 1` and `+ 9`, `final` at `+ 10`), `Leaderboard.finalOn`, and an empty list.
- [ ] T049 [P] [US3] Write the Challenge read tests in `Challenge.Tests/Integration/`, with T012's seeding helper:
  - `ProgressReadTests.cs`: `getMyProgress` returns the caller's §6 `MemberProgress.countedDays`
    and `MemberProgress.percentComplete`, with the target; zeros for not joined, an unknown
    challenge, or a join not yet processed.
  - `LeaderboardReadTests.cs`: `getLeaderboard` applies T048's policy to seeded §7 items; `404`
    for an unknown challenge; `400` for a bad `today`.
  - `PrivacyMatrixTests.cs` (FR-020, FR-031, SC-005, SC-006): member A's seeded progress, read by
    member B, a manager of A's team and an administrator, gives a body byte-identical to the one
    for a member with no data; no response from any operation carries a user ID;
    a team of 2 is suppressed for every role, including its own members; no operation lists who
    joined.
  - `ProgressStoreOutageTests.cs` (FR-021): with the table missing, or `Progress__ServiceUrl` at a
    closed port, `getMyProgress` and `getLeaderboard` give `503` `ProgressUnavailable` within
    `Progress__TimeoutMs`, logged as `progress_read_failed` with `kind` (§16 `LogEvent`); the
    relational operations still work.
  - Extend `EndpointEnumerationTests.cs` for both operations, and `LogPrivacyTests.cs`: no
    progress figure appears next to a user ID in any entry.
  - Every body passes `AssertMatchesContract`.
- [ ] T050 [P] [US3] Write the dispatcher tests (research R11): `dispatcher/test/routing.test.ts` loads five rules, the four of `data-model.md` §15 `RoutingRule.name` plus `activity-logged-to-streak-processor` unchanged; `dispatcher/test/startup.test.ts` refuses a missing `CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL` and starts with `challenge-processor` registered.
- [ ] T051 [P] [US3] Write the library tests ([contracts/ui-components.md](contracts/ui-components.md)):
  - `frontend/ui-components/src/components/tp-leaderboard/tp-leaderboard.spec.tsx`: every row of
    the rendering table (ranked, unranked, empty, each `results` caption, `loading`,
    `unavailable`), `<caption>` and `<th scope="col">`, `aria-current` and "Your team" on the own
    team, repeated rank numbers for ties, and the parts.
  - `frontend/ui-components/src/components/tp-progress-card/tp-progress-card.spec.tsx`: each
    state, value clamping, the `role="status" aria-live="polite"` value line, the ring's label,
    and `href`.
  - Extend `frontend/ui-components/src/tokens/contrast.test.ts`: text on
    `--tp-color-leaderboard-own-team` reaches 4.5:1.
- [ ] T052 [P] [US3] Write the app tests:
  - `frontend/web/src/tests/challenges.test.ts`: `watchProgress` resolves on the first changed
    reading, after `timeoutMs` with the last one, and at once on abort, skipping failed readings;
    `leaderboardRows` adds team names and "Unknown team".
  - Extend `challenge-detail.test.ts`: when joined, the progress card and the leaderboard render
    with the own team marked; a `503` on either marks only that area unavailable; after a join,
    `watchProgress` runs and the leaderboard is re-read once on a change.
  - Extend `dashboard.test.ts`: the Challenges section shows one card per active joined
    challenge with the own team's standing line, the empty state with a link, the unavailable
    state with habits and streaks unaffected, and `watchProgress` after a log of a matching
    activity type only.
  - Extend `challenge-api-client.test.ts` for `getProgress` and `getLeaderboard`.

### Implementation for User Story 3

- [ ] T053 [P] [US3] Implement `challenge-processor/src/scoring.ts` per `data-model.md` §10 `ScoringRules`: the counting window, counted dates from day statuses, member `percentComplete`, and the standing update from old and new `countedDays`. Pure `YYYY-MM-DD` arithmetic with no time zone. Make T044 pass.
- [ ] T054 [US3] Implement `challenge-processor/src/progress-store.ts` (research R5, R6):
  - A consistent `Query` of the member partition (`USER#<userId>`), and `GetItem` of a team
    standing.
  - Put builders for:
    - `data-model.md` §4 `MemberLock.pk`, `MemberLock.sk` and `MemberLock.version`.
    - §5 `DayStatus.pk`, `DayStatus.sk`, `DayStatus.status`, `DayStatus.changedAt`,
      `DayStatus.eventId` and `DayStatus.expiresAt`.
    - §6 `MemberProgress.pk`, `MemberProgress.sk`, `MemberProgress.challengeId`,
      `MemberProgress.teamId`, `MemberProgress.activityType`, `MemberProgress.startDate`,
      `MemberProgress.endDate`, `MemberProgress.joinedOn`, `MemberProgress.target`,
      `MemberProgress.countedDates` (omitted when empty), `MemberProgress.countedDays`,
      `MemberProgress.percentComplete`, `MemberProgress.reachedTargetOn` (set once, never
      cleared), `MemberProgress.version` and `MemberProgress.updatedAt`.
    - §7 `TeamStanding.pk`, `TeamStanding.sk`, `TeamStanding.challengeId`,
      `TeamStanding.teamId`, `TeamStanding.target`, `TeamStanding.participants`,
      `TeamStanding.score`, `TeamStanding.cappedDays`, `TeamStanding.percentComplete`,
      `TeamStanding.version` and `TeamStanding.updatedAt`.
  - Each versioned put carries `version + 1` and the condition on the version read, or
    `attribute_not_exists(pk)` for the first.
- [ ] T055 [US3] Implement `challenge-processor/src/handler.ts` with `createConsumer` (depends on T013, T053, T054, research R6):
  - Accept `teampulse.challenge`/`ChallengeJoined`, `teampulse.tracking`/`ActivityLogged`,
    `teampulse.tracking`/`StreakUpdated` and `teampulse.habit`/`HabitCompleted`, all version 1,
    on `CHALLENGE_PROCESSOR_TABLE_NAME`.
  - `ActivityLogged` and `ChallengeJoined` follow research R6's steps, with the member lock,
    §5's replacement rule, and one `ChallengeProgressUpdated` (§14 `IntegrationEvent` fields from
    the new §7 item) per changed standing. Log `standing_updated` with IDs only (§16 `LogEvent`).
  - `StreakUpdated` and `HabitCompleted` return `unchanged` until T074.
  - Make T045 pass.
- [ ] T056 [US3] Make the processor hold under T046 and T047: the lock and standing versions must cancel a concurrent stale write so the module re-runs on fresh reads, and "changed" compares against values read in the same attempt. Fix whatever they expose. Record any rule clarification in `backend/services/challenge/scoring-rules/README.md`, add the case to `cases.json`, and record findings in research.md as a new R19 "Implementation findings".
- [ ] T057 [US3] Register `challenge-processor` in `dispatcher/src/functions.ts` (`import('@teampulse/challenge-processor')`), add the four rules of `data-model.md` §15, each with its `RoutingRule.name`, `RoutingRule.source`, `RoutingRule.detailType` and `RoutingRule.targets`, to `contracts/events/routing.json`, and change the `HabitCompleted` sample in `smoke/checks/dispatcher.ts` to `teampulse.habit`/`HabitArchived` (research R11), all in one change. Make T050 pass.
- [ ] T058 [P] [US3] Add the leaderboard policy in `Challenge.Api/Domain/Leaderboards/`: `StandingSnapshot.cs` (§7 `TeamStanding.teamId`, `TeamStanding.participants`, `TeamStanding.score`, `TeamStanding.percentComplete`), `LeaderboardResults.cs` and `Leaderboard.cs` with `data-model.md` §12 `Leaderboard.MinimumGroupSize`, `Leaderboard.rank`, `Leaderboard.results` and `Leaderboard.finalOn`. Make T048 pass.
- [ ] T059 [US3] Add the progress reads (depends on T014, T058):
  - `Challenge.Api/Application/Abstractions/IProgressQueries.cs` (own progress, a challenge's
    standings, own badges for T077) and `ProgressStoreUnavailableException.cs`.
  - `Challenge.Api/Application/Enrollments/Queries/GetMyProgressQuery.cs` +
    `GetMyProgressHandler.cs`, and `Challenge.Api/Application/Leaderboards/Queries/GetLeaderboardQuery.cs`
    + `GetLeaderboardHandler.cs` (validates `today`, `404` for an unknown challenge, applies
    `Leaderboard`), with their `Models/`. Unavailability → `FailureKind.Unavailable`.
  - `progress_read_failed` in `ChallengeLog.cs` (§16).
  - `Challenge.Api/Infrastructure/Progress/DynamoProgressQueries.cs`: `GetItem` on
    `USER#<sub>`/`PROGRESS#<challengeId>` and `Query` on `CHALLENGE#<challengeId>` with
    `begins_with(sk, "TEAM#")`, keys from the caller's `sub` only; failures through
    `DynamoStoreFailure`.
  - `AddTeamPulseDynamoStore<…>("Progress")` in `InfrastructureSetup.cs`, with
    `Progress__TableName` defaulting to `challenge-progress` (§17).
- [ ] T060 [US3] Add `Challenge.Api/Api/Enrollments/` `getMyProgress` and `Challenge.Api/Api/Leaderboards/LeaderboardEndpoints.cs` with `Contracts/ProgressResponse.cs` and `Contracts/LeaderboardResponse.cs` (suppressed figures as `null`, no extra properties), with `503` `ProgressUnavailable`. Remove `getMyProgress` and `getLeaderboard` from `PendingOperationIds`. Make T049 pass.
- [ ] T061 [P] [US3] Add the library pieces: `--tp-color-leaderboard-own-team` in `frontend/ui-components/src/tokens/tokens.css`; `src/components/tp-leaderboard/` and `src/components/tp-progress-card/` (`.tsx` and `.css`) per [contracts/ui-components.md](contracts/ui-components.md), reusing `tp-progress-ring`; previews in `src/index.html`; regenerated `src/components.d.ts` and `src/svelte-elements.d.ts`; registration in the app's `components-registered.test.ts` expectations. Make T051 pass.
- [ ] T062 [P] [US3] Add `challengeApi.getProgress` and `getLeaderboard` to `frontend/web/src/lib/api/client.ts`, and `frontend/web/src/lib/challenges.ts` with `watchProgress` and `leaderboardRows` per [contracts/web-routes.md](contracts/web-routes.md) "Helpers".
- [ ] T063 [US3] Show own progress and the leaderboard on `frontend/web/src/routes/(app)/challenges/[challengeId]/+page.svelte` (`data-model.md` §18 `AppChallengeState`: `progress`, `progressState`, `leaderboard`, `leaderboardState`), with team names from `allTeams()` and the own team from the session's `team_id`, and `watchProgress` after a join (depends on T061, T062).
- [ ] T064 [US3] Add the Challenges section to the dashboard in `frontend/web/src/routes/(app)/+page.svelte`, holding `data-model.md` §18 `AppChallengeState.myChallenges`: `listChallenges?joined=true&status=active`, then progress and leaderboard per challenge, loaded after the habits and streaks; `watchProgress` with one `AbortController` per challenge after a log whose activity type matches. Make T052 pass.
- [ ] T065 [US3] Extend `smoke/checks/challenges.ts` (quickstart section 4, research R16):
  - One member of the three-person team creates an exercise habit and logs today as done
    through Tracking's API.
  - Within 10 s: their progress is 1 of 1 (100%); the leaderboard ranks their team at 33% with
    a score of 1 and 3 participants; the one-member team is unranked with every figure `null`,
    also when read with that member's own token.
  - A `ChallengeProgressUpdated` under the log's `X-Correlation-ID` validates against its schema.
  - Another member's token reading the first member's progress gets zeros.
  - Changing today to missed returns the progress and the team to 0.

**Checkpoint**: User Stories 1 to 3 work. Logged days become personal progress and team standings
within seconds, and no individual figure reaches anyone else.

---

## Phase 6: User Story 4 - Earn badges for milestones (Priority: P2)

**Goal**: the processor awards each badge once, when its rule is first met, and members see their
collection with the date earned. Nobody else can read it.

**Independent Test**: for a fresh member, log a first done day, seed a 7-day run on the bus, mark
a habit as completed and reach a challenge's target. Each of the four badges appears once in the
member's collection and as one `BadgeAwarded`. Redelivering the events awards nothing. No other
user, in any role, can read the member's badges.

### Tests for User Story 4

- [ ] T066 [P] [US4] Write `challenge-processor/test/badges.test.ts`: for every case in `backend/services/challenge/badge-rules/cases.json`, `badges.ts` awards exactly the step's `expectedAwards`; every `BadgeRule.kind` in `badges.json` is one `badges.ts` evaluates (`data-model.md` §11).
- [ ] T067 [P] [US4] Write `challenge-processor/test/badges.integration.test.ts` against DynamoDB Local:
  - `first-step` on the first done day and not on a missed one; `one-week-strong` and not
    `thirty-day-habit` on a jump from 5 to 9; `goal-achieved` on `HabitCompleted`;
    `challenge-finisher` when a progress item reaches its target, with §8
    `BadgeAward.awardedOn` from §6 `MemberProgress.reachedTargetOn`.
  - Each §8 item has `BadgeAward.badgeId`, `BadgeAward.awardedOn`, `BadgeAward.eventId` and
    `BadgeAward.awardedAt`; each award publishes one `BadgeAwarded` that passes `validateEvent`
    against `badge-awarded.schema.json` and carries only `userId` and `badgeId` (§14).
  - Two events awarding the same badge concurrently award it once.
  - A badge is kept after a correction that undoes its trigger (FR-023).
  - A `StreakUpdated` below every threshold, or for held badges, writes nothing (research R12).
- [ ] T068 [P] [US4] Extend `challenge-processor/test/ordering.property.test.ts` and `redelivery.integration.test.ts`: random histories now include `StreakUpdated` and `HabitCompleted`; the final badge set equals the one computed from the event history; redelivery awards nothing and publishes nothing (SC-003, SC-004).
- [ ] T069 [P] [US4] Write the Challenge badge tests:
  - `Challenge.Tests/Unit/BadgeCatalogTests.cs`: the embedded catalog loads in file order, ids
    match `data-model.md` §11 `Badge.id` and are unique, `Badge.name` and `Badge.description`
    fit their lengths, and every `BadgeRule.kind` is one the badge-rules README lists.
  - `Challenge.Tests/Integration/BadgeReadTests.cs`: `getMyBadges` returns every catalog badge
    with `earnedOn` from the caller's seeded §8 `BadgeAward.awardedOn`, and none earned for a new
    member; the body passes `AssertMatchesContract`.
  - Extend `PrivacyMatrixTests.cs` (member A's badges never reach B, a manager or an
    administrator; the body equals a new member's), `ProgressStoreOutageTests.cs` (`503`) and
    `EndpointEnumerationTests.cs` for `getMyBadges`.
- [ ] T070 [P] [US4] Write `frontend/ui-components/src/components/tp-badge/tp-badge.spec.tsx` (earned and not earned, the date formatted with the locale, `<article>` with a heading, the parts) and extend `contrast.test.ts` for `--tp-color-badge-earned` and `--tp-color-badge-locked` against `--tp-color-surface` ([contracts/ui-components.md](contracts/ui-components.md)).
- [ ] T071 [P] [US4] Write `frontend/web/src/tests/badges.test.ts` (earned first in catalog order, the loading and unavailable states) and extend `challenge-api-client.test.ts` for `getBadges`.

### Implementation for User Story 4

- [ ] T072 [P] [US4] Implement `challenge-processor/src/badges.ts`: import `badge-rules/badges.json` with `with { type: 'json' }`, evaluate each `BadgeRule.kind` per `data-model.md` §11, and build the put of §8 `BadgeAward.pk`, `BadgeAward.sk`, `BadgeAward.badgeId`, `BadgeAward.awardedOn`, `BadgeAward.eventId` and `BadgeAward.awardedAt`, with `attribute_not_exists(pk)`. Make T066 pass.
- [ ] T073 [US4] Add the `BadgeAward` items to the member partition read in `challenge-processor/src/progress-store.ts`, so held badges are known in every attempt.
- [ ] T074 [US4] Award badges in `challenge-processor/src/handler.ts` (depends on T072, T073, research R6, R8): `first-step` on a done `ActivityLogged`; `challenge-finisher` from `ActivityLogged` and `ChallengeJoined` when a progress item reaches its target; `longestStreakAtLeast` badges on `StreakUpdated` (no member lock); `goal-achieved` on `HabitCompleted`. One `BadgeAwarded` per award, and `badge_awarded` logged with `badgeId` only (§16 `LogEvent`). Switch T046's transaction-size figures to the badge case (47 commits, 48 rejects). Make T046, T067 and T068 pass.
- [ ] T075 [P] [US4] Add `Challenge.Api/Domain/Badges/BadgeCatalog.cs` and `Badge.cs`, reading `badges.json` embedded in `TeamPulse.Challenge.Api.csproj` as an `EmbeddedResource` linked from `../badge-rules/badges.json` with a fixed `LogicalName`. Make `BadgeCatalogTests` pass.
- [ ] T076 [US4] Add the badge read to `Challenge.Api/Infrastructure/Progress/DynamoProgressQueries.cs`: `Query` on `USER#<sub>` with `begins_with(sk, "BADGE#")`.
- [ ] T077 [US4] Add `Challenge.Api/Application/Badges/Queries/GetMyBadgesQuery.cs` + `GetMyBadgesHandler.cs` with `Models/BadgeCollectionModel.cs`, and `Challenge.Api/Api/Badges/BadgeEndpoints.cs` with `Contracts/BadgeCollectionResponse.cs`: `GET /api/challenges/badges`, mapped before the `{challengeId:guid}` routes, `503` `ProgressUnavailable` (depends on T075, T076). Remove `getMyBadges` from `PendingOperationIds`. Make T069 pass.
- [ ] T078 [P] [US4] Add `--tp-color-badge-earned` and `--tp-color-badge-locked` to `tokens.css`, `frontend/ui-components/src/components/tp-badge/` (`.tsx`, `.css`), its preview and typings. Make T070 pass.
- [ ] T079 [US4] Add `challengeApi.getBadges` to `frontend/web/src/lib/api/client.ts`, `frontend/web/src/routes/(app)/challenges/badges/+page.svelte` (`data-model.md` §18 `AppChallengeState` `badges`, `badgesState`), and a "Badges" link on the challenge list. Remove the now-empty `PendingOperationIds` override from `Challenge.Tests/ConformanceTests.cs`. Make T071 pass.
- [ ] T080 [US4] Extend `smoke/checks/challenges.ts` (quickstart section 5, research R16):
  - The member from T065 holds `first-step` and `challenge-finisher`, both earned today from
    T065's done day on the target-1 challenge, and both kept after the change to missed.
  - The member logs today as done again: the progress returns to 1 of 1, and no second
    `BadgeAwarded` for either badge appears under that log's correlation ID.
  - With `smoke/bus-seed.ts`, seed six earlier done days for the habit, then log today through
    Tracking: `one-week-strong` appears within 10 s.
  - Mark a habit as completed through Habit's API: `goal-achieved` appears.
  - Each award matches one `BadgeAwarded` validated against its schema, with no badge text.
  - Another member's `getMyBadges` shows none earned.

**Checkpoint**: all four user stories work. Badges are awarded once, never withdrawn, and readable
only by their holder.

---

## Phase 7: Polish & cross-cutting concerns

**Purpose**: the privacy scan, load, documentation and the final checks that span every story.

- [ ] T081 Finish `smoke/checks/challenges.ts` with the privacy scan (FR-032, SC-007, quickstart section 6), using `smoke/loki.ts`: under the run's correlation IDs, Loki holds `challenge_joined` (challenge), `event_delivered` (dispatcher), `event_processed` and `standing_updated` (challenge-processor); no entry from challenge, the dispatcher, streak-processor or challenge-processor, and no event in `/_local/events`, contains a challenge name or description, a habit name or a session token; `/_local/dead-letters?function=challenge-processor` holds nothing from this run.
- [ ] T082 [P] Write the named-only `challenges-load` check in `smoke/checks/challenges-load.ts`, and add it to `NAMED_ONLY_CHECK_NAMES` in `smoke/registry.ts` (SC-001, SC-008, research R14):
  - `CHALLENGES_LOAD_MEMBERS` members (default 10) in two teams join one challenge, then log today
    as done at once through the API.
  - Each member polls `getMyProgress` every 1 s from the moment its `PUT` returns; require a 95th
    percentile of at most 5 s, and print it.
  - Every `ChallengeProgressUpdated` appears within 10 s of its `ActivityLogged`'s `receivedAt`.
  - SC-002: the members are new, so each log earns `first-step`. Each member also polls
    `getMyBadges` every 1 s from its `PUT`; require a 95th percentile of at most 5 s until
    `first-step` shows, and print it.
  - With 100 challenges created, time `listChallenges` for each filter change and print the
    95th percentile against SC-008's 1 s.
- [ ] T083 [P] Update `README.md`: a challenges section (create, join, last day to join, progress, the leaderboard and its minimum group size of 3, provisional and final results, badges), the walkthrough steps (SC-009), the new smoke checks, and the `/_local/events` and dead-letter commands for `challenge-processor`.
- [ ] T084 [P] Update `CLAUDE.md`: repository status (slice 6 is built), `TeamPulse.BuildingBlocks.DynamoDb`, the `challenge` migrations command, the `@teampulse/challenge-processor` workspace and its tests (`CHALLENGE_PROPERTY_SEED`), the rules folders, the `challenges` and `challenges-load` smoke checks, and the root namespace finding from the path conventions if it applied.
- [ ] T085 Measure the dispatcher's memory with both functions under `challenges-load`, and raise its Compose limit above `192M` only if needed. Check that `.github/workflows/ci.yml` reaches `@teampulse/challenge-processor` and Challenge's container tests. Record both in research.md R19.
- [ ] T086 [P] Re-read `docs/architecture/system-design.md` D14, D23, D24 and sections 3, 4.3, 5, 7, 8, 9.2 and 10 against what was built. Fix any drift there, in this feature's [contracts/](contracts/) or in the repository's root `contracts/`, before finishing.
- [ ] T087 Run every check and record the results in research.md R19 (SC-003 to SC-007):
  - `dotnet build`, `dotnet test` and `dotnet ef migrations has-pending-model-changes --project
    services/challenge/TeamPulse.Challenge.Api` from `backend/`.
  - `npm run build`, `npm run lint` and `npm test` from the root.
  - `docker compose up -d --build --wait`, then `docker compose run --rm smoke`, `smoke
    challenges` and, on a freshly reset stack, `smoke challenges-load`.
- [ ] T088 Run [quickstart.md](quickstart.md) end to end on a fresh installation (`docker compose down -v` first), including the timed walkthrough (SC-009, under 10 minutes). Fix anything that doesn't match, in the code or in quickstart.md.

---

## Dependencies & execution order

### Phase dependencies

- **Setup (Phase 1):** no dependencies. T004 needs T003; T006 needs T004 and T005.
- **Foundational (Phase 2):** needs Setup, and blocks every story. T013 needs T010. T014 needs
  T011; T015 needs T014. T017 needs T002 and T016.
- **US1 (Phase 3):** needs Foundational.
- **US2 (Phase 4):** needs US1's aggregate, tables and challenge endpoints (T022–T027), because a
  join needs a challenge. Its UI builds on T028.
- **US3 (Phase 5):** the processor track (T044–T047, T053–T057) needs only Foundational and can
  start alongside US1 and US2. The read side (T058–T060) needs T014 and T017. The UI (T063, T064)
  and the smoke step (T065) need US2's join.
- **US4 (Phase 6):** needs US3's processor (T055) and read wiring (T059). It is independent of
  US3's UI.
- **Polish (Phase 7):** needs every story to be complete.

### User story dependencies

- **US1 (P1):** the MVP. It needs only Foundational.
- **US2 (P1):** builds on US1 (a challenge to join).
- **US3 (P1):** consumes US2's `ChallengeJoined`; its processor can be built and tested in
  isolation against DynamoDB Local before US2 lands.
- **US4 (P2):** extends US3's processor and read side.

### Within each story

- Tests first, and confirmed failing.
- Rules and domain types, then stores and handlers, then endpoints, then the UI, then the smoke
  steps.
- The `challenges.ts` smoke file is extended in order: T030 → T043 → T065 → T080 → T081.
- `PendingOperationIds` shrinks in order: T027 (four) → T039 → T060 (two) → T077, and T079 removes
  the override.

### Parallel opportunities

- **Setup:** T002, T003, T005 and T007 together.
- **Foundational tests:** T008–T012 together. **Implementation:** T013, T014 and T016 together,
  then T015 and T017.
- **US1:** tests T018–T021 together; then T022, T023, T024 and T028 together.
- **US2:** tests T031–T035 together; then T036 and T040 together.
- **US3:** tests T044–T052 together. Then three tracks side by side: the processor (T053 → T054 →
  T055 → T056 → T057), the service (T058 → T059 → T060) and the UI (T061, T062 → T063, T064).
- **US4:** tests T066–T071 together. Then the processor (T072 → T073 → T074), the service (T075,
  T076 → T077) and the UI (T078 → T079).
- **Polish:** T082, T083, T084 and T086 together.

---

## Parallel example: User Story 3

```bash
# All US3 tests at once:
Task: "T044 scoring.test.ts against scoring-rules/cases.json"
Task: "T045 handler.integration.test.ts on DynamoDB Local"
Task: "T046 redelivery.integration.test.ts"  ;  Task: "T047 ordering.property.test.ts"
Task: "T048 LeaderboardTests"  ;  Task: "T049 progress, leaderboard, privacy and outage tests"
Task: "T050 dispatcher routing + startup"  ;  Task: "T051 tp-leaderboard + tp-progress-card specs"
Task: "T052 challenges/detail/dashboard app tests"

# Then three implementation tracks side by side:
Task: "T053 scoring.ts" → "T054 progress-store.ts" → "T055 handler.ts" → "T056 hardening" → "T057 register + routing"
Task: "T058 Domain/Leaderboards" → "T059 Application + DynamoProgressQueries" → "T060 Api endpoints"
Task: "T061 library components" + "T062 client + challenges.ts" → "T063 challenge page" → "T064 dashboard"
```

---

## Implementation strategy

### MVP first (User Story 1 only)

1. Phase 1 (Setup) and Phase 2 (Foundational).
2. Phase 3 (US1): administrators create and delete challenges, and everyone sees them.
3. **Stop and validate:** quickstart sections 1 and 2, plus `smoke challenges`.

### Incremental delivery

1. Foundation → US1 (challenges exist: the MVP).
2. + US2: members filter and join; `ChallengeJoined` on the bus.
3. + US3: progress, standings and the leaderboard, with suppression (the slice's visible result).
4. + US4: badges.
5. Polish: privacy scan, load check, docs and the full quickstart.

Each step leaves `dotnet test`, `npm test` and `smoke all` green.

---

## Notes

- [P] tasks touch different files and depend on no unfinished task.
- Commit only when the user asks (CLAUDE.md).
- Record any finding that changes a design decision in research.md R19. If it contradicts the
  system design, update its decision log first.
