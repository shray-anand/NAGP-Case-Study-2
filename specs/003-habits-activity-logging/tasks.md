---

description: "Task list for the Habits and Activity Logging slice"
---

# Tasks: Habits and Activity Logging

**Input**: design documents in `specs/003-habits-activity-logging/`: [plan.md](plan.md),
[spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/) and [quickstart.md](quickstart.md). The canonical contracts were written
in the plan phase:
- [`contracts/openapi/habit.yaml`](../../contracts/openapi/habit.yaml)
- [`contracts/openapi/tracking.yaml`](../../contracts/openapi/tracking.yaml)
- the four `contracts/events/*.schema.json` files

**Tests**: included, because the spec requires them (FR-026, FR-033, FR-034, SC-004 to SC-007) and
the constitution's quality gates need unit, contract and authorization tests. Within each phase,
write the test tasks first and confirm they fail until the implementation lands.

**Contract test**: `ConformanceTests` compares the whole contract with the served document, and
the contracts already list every operation. T018 adds a `PendingOperationIds` override to
`ServiceConformanceTests`, so each service can name the operations it doesn't serve yet. Each
story removes its operations from that list. When the last one lands (T072 for Habit, T061 for
Tracking), the override is deleted. `dotnet test` stays green at every checkpoint.

**Response shapes**: every integration test that checks a response body also checks it against
the contract with the factory's `AssertMatchesContract` (slice 3's `ContractSchema`). Every
recorded event is checked with `AssertEventMatchesContract` (T017).

**Organization**: tasks are grouped by user story (US1–US5 in spec.md). Versions come from
research R1. Pin them only in `Directory.Packages.props`.

**Field rules**: `data-model.md` is the canonical source for every column, rule, event field and
setting. Tasks cite it as `data-model.md` §N `Entity.field` instead of repeating the constraints.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US5 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **Habit service:** `backend/services/habit/TeamPulse.Habit.Api/`, called `Habit.Api/` below
- **Habit tests:** `backend/services/habit/TeamPulse.Habit.Tests/`, called `Habit.Tests/` below
- **Event Tracking service:** `backend/services/tracking/TeamPulse.Tracking.Api/`, called
  `Tracking.Api/` below
- **Event Tracking tests:** `backend/services/tracking/TeamPulse.Tracking.Tests/`, called
  `Tracking.Tests/` below
- **BuildingBlocks:** `backend/building-blocks/`, with `BuildingBlocks/`, `Persistence/`,
  `Testing/` and `BuildingBlocks.Tests/` for its four projects
- **App:** `frontend/web/`. **Library:** `frontend/ui-components/`
- **Local infrastructure:** `infra/local/` and `compose.yaml`

Run `dotnet` commands from `backend/`. On this machine Docker runs inside WSL: run `docker …` as
`wsl -d Ubuntu-24.04 --cd /mnt/c/Playground/NAGP/case-study-1 -- docker …`. The integration tests
need Docker (CLAUDE.md, `dotnet test`).

Every C# file follows the CLAUDE.md conventions: XML documentation, regions in the fixed order,
one top-level type per file, and explicit constructors with `private readonly` fields.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: add the new pin, the project references and the local configuration both services
need (research R1, R17).

- [X] T001 Add the pins and package references (research R1):
  - Add `AWSSDK.EventBridge` `4.0.101.12` to `backend/Directory.Packages.props`, and reference it
    from `backend/building-blocks/TeamPulse.BuildingBlocks.Persistence/TeamPulse.BuildingBlocks.Persistence.csproj`.
  - Move the `Testcontainers.PostgreSql` reference from the Identity test project to
    `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/TeamPulse.BuildingBlocks.Testing.csproj`.
  - Confirm `AWSSDK.Core` resolves transitively under warnings-as-errors. If it doesn't, pin it,
    and record the outcome in research.md as a new R18 "Implementation findings".
- [X] T002 [P] Set up the Habit and Tracking projects for a database, following
  `backend/services/identity/TeamPulse.Identity.Api/TeamPulse.Identity.Api.csproj`:
  - In `Habit.Api/TeamPulse.Habit.Api.csproj` and `Tracking.Api/TeamPulse.Tracking.Api.csproj`,
    add `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Relational`,
    `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.Design` (with
    `PrivateAssets="all"`) and a project reference to `TeamPulse.BuildingBlocks.Persistence`.
  - In `backend/services/habit/Dockerfile` and `backend/services/tracking/Dockerfile`, copy the
    Persistence csproj before restore, as the Identity Dockerfile does.
- [X] T003 [P] Extend the app's `generate` script in `frontend/web/package.json` so it also writes
  `src/lib/api/generated/habit.d.ts` and `src/lib/api/generated/tracking.d.ts` from
  `contracts/openapi/habit.yaml` and `contracts/openapi/tracking.yaml` (research R13).
- [X] T004 [P] Configure both services in `compose.yaml` with the settings in `data-model.md` §7
  `ConfigurationSetting.name`:
  - **`habit` and `tracking`:** `Database__Host`, `Database__Name`, `Database__Username`,
    `Database__SslMode=Disable`, `Events__ServiceUrl=http://event-dispatcher:8080` and
    `AWS_REGION=us-east-1`. Add `depends_on: postgres: service_healthy`, keeping
    `secrets-init`.
  - **`tracking` only:** `HabitApi__BaseUrl=http://habit:8080`.
  - **`.env.example`:** document the new optional overrides (`Outbox__*`, `HabitApi__TimeoutMs`).

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: the shared plumbing every story uses (research R2–R6, R14, R15, R17):
- handler results
- the envelope and the outbox
- test fixtures
- the dispatcher's inspection endpoint
- the library components
- the app helpers

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [X] T005 [P] Write `BuildingBlocks.Tests/Application/FailureResultsTests.cs`. Each `FailureKind`
  maps to its status: Validation `400` with `errors`, Unauthorized `401`, Forbidden `403`,
  NotFound `404`, Conflict `409` and Unavailable `503`. Every body carries `correlationId` and
  `traceId` (research R2).
- [X] T006 [P] Write `BuildingBlocks.Tests/Contracts/EventEnvelopeTests.cs`. An
  `EventEnvelope<TData>` serialises with exactly the properties of
  `contracts/events/envelope.schema.json`, camelCase, with `traceparent` omitted when null and
  `null` written inside `data`.
- [X] T007 [P] Write `BuildingBlocks.Tests/Outbox/OutboxUnitTests.cs`, with no database (research R3,
  R4):
  - **Recording:** `Outbox.Add` builds an `OutboxMessage` whose `data-model.md` §3
    `OutboxMessage.id` equals the envelope's `eventId` (a version 7 UUID). Its
    `OutboxMessage.detail` holds the envelope with `CorrelationId.Current` and the current
    `Activity`'s `traceparent`. `OutboxMessage.occurred_at` and `OutboxMessage.next_attempt_at`
    both equal the `TimeProvider` time.
  - **Backoff:** `OutboxMessage.next_attempt_at` after failures 1, 2, 5 and 10 is now + 2, 4, 30
    and 30 seconds with `Outbox__MaxBackoffMs = 30000`.
- [X] T008 [P] Write `BuildingBlocks.Tests/Outbox/EventsOptionsTests.cs`. The rules in
  `data-model.md` §7 for `ConfigurationSetting.name` `Events__BusName`, `Events__ServiceUrl`,
  `Outbox__PollIntervalMs` and `Outbox__MaxBackoffMs`:
  - Defaults apply.
  - An empty bus name, a relative URL, a non-http scheme, and values outside the ranges each fail
    with the setting's name and no value.
  - `ConfigurationSetting.name` `AWS_REGION`: missing while `Events__ServiceUrl` is unset fails,
    naming `AWS_REGION`. Missing while `Events__ServiceUrl` is set passes.
- [X] T009 [P] Write `BuildingBlocks.Tests/Testing/EventSchemaTests.cs` for
  `ContractSchema.LoadEventSchema` (research R6). For each of the four event schemas:
  - A valid `data` object passes.
  - An extra property fails, and so does a value outside the `activityType` enum.
  - `ActivityLogged` accepts `previousStatus: null` and rejects a malformed `activityDate`.
  - `XSource`, `XDetailType` and `XSchemaVersion` are read from the file.
- [X] T010 [P] Write `infra/local/event-dispatcher/test/recent-events.test.ts`
  ([dispatcher contract](contracts/dispatcher-local-events.md)):
  - Accepted entries appear newest first, with `receivedAt`, `eventBusEventId`, `source`,
    `detailType`, `rules` and the parsed `detail`.
  - Rejected entries never appear.
  - The `correlationId` and `detailType` filters work.
  - `limit` defaults to 100, and `0` or `501` gives `400`.
  - The buffer keeps only the newest 500.

### Implementation for the foundation

- [X] T011 Move Identity's `Application/Common/Result.cs`, `Failure.cs`, `FailureKind.cs`,
  `PageRequest.cs`, `Application/Validation/FieldErrors.cs` and `Api/FailureResults.cs` to
  `BuildingBlocks/Application/` (namespace `TeamPulse.BuildingBlocks.Application`), making them
  public (research R2).
  - Add `FailureKind.Forbidden` and `FailureKind.Unavailable`, with the `Failure.Forbidden(detail)`
    and `Failure.Unavailable(detail)` factories, and map them to `403` and `503`.
  - Update every Identity `using` and delete the old files.
  - Identity's tests still pass unchanged. Makes T005 pass.
- [X] T012 [P] Create `BuildingBlocks/Contracts/EventEnvelope.cs`:
  `EventEnvelope<TData>(Guid EventId, int SchemaVersion, DateTimeOffset OccurredAt, string CorrelationId, string? Traceparent, TData Data)`
  (system design D17). Makes T006 pass.
- [X] T013 Create the outbox recording side in `Persistence/Outbox/` (research R3, D20):
  - `OutboxMessage.cs`, with every column of `data-model.md` §3: `OutboxMessage.id`,
    `OutboxMessage.detail_type`, `OutboxMessage.detail`, `OutboxMessage.occurred_at`,
    `OutboxMessage.published_at`, `OutboxMessage.attempts`, `OutboxMessage.next_attempt_at` and
    `OutboxMessage.last_error`.
  - `OutboxModelBuilderExtensions.AddTeamPulseOutbox(ModelBuilder)`, which maps the table
    `outbox_messages` with explicit snake_case columns and the partial index from §3.
  - `IOutbox.cs`, and `Outbox.cs` with `Add(string detailType, int schemaVersion, object data)`.
    It adds the message to the scoped `DbContext` and serialises the envelope with the web
    defaults.
  - `OutboxSignal.cs`: a singleton that the unit of work pulses after commit.
  - Makes the recording half of T007 pass.
- [X] T014 Create the bus client in `Persistence/Outbox/` (research R5):
  - `EventsOptions.cs` and `OutboxOptions.cs`, with validators for `data-model.md` §7
    `ConfigurationSetting.name` `Events__BusName`, `Events__ServiceUrl`, `Outbox__PollIntervalMs`
    and `Outbox__MaxBackoffMs`. The `EventsOptions` validator also requires
    `ConfigurationSetting.name` `AWS_REGION` when `Events__ServiceUrl` is unset, so a missing
    region fails at startup and not at the first publish.
  - `IEventBusClient.cs`: `PutEventsAsync(IReadOnlyList<BusEntry>, CancellationToken)`, returning
    one result per entry.
  - `EventBridgeBusClient.cs` over `IAmazonEventBridge`. When `Events__ServiceUrl` is set, it uses
    that endpoint and `AnonymousAWSCredentials`; otherwise the default region and credential
    chain. It has a 5 s timeout.
  - Makes T008 pass.
- [X] T015 Create `Persistence/Outbox/OutboxPublisher.cs`, `OutboxLog.cs` and `OutboxSetup.cs`
  (research R4, R16):
  - **`OutboxPublisher<TContext>`:** the loop from R4: the signal or the poll, then a
    `FOR UPDATE SKIP LOCKED` batch of 10 and one `PutEvents` call.
    - Each entry has `Source = teampulse.<service name>` from the `TeamPulseServiceDescriptor`,
      and `Time` set to `data-model.md` §3 `OutboxMessage.occurred_at`.
    - Per entry, it sets `OutboxMessage.published_at`, or `OutboxMessage.attempts`,
      `OutboxMessage.next_attempt_at` and `OutboxMessage.last_error` (the error code only).
    - It loops again at once after a full batch, and removes published rows older than 7 days,
      500 at a time, every 10 minutes.
  - **`OutboxLog`:** `data-model.md` §6 `LogEvent.eventName` values `event_published` (Debug) and
    `event_publish_failed` (Warning), with the fields listed there.
  - **Tracing:** one `outbox publish` span of kind Producer per batch, from a new
    `TeamPulse.Outbox` `ActivitySource`, linked to each row's stored `traceparent`. Register the
    source in `BuildingBlocks/Telemetry/TelemetrySetup.cs`.
  - **`OutboxSetup.AddTeamPulseOutbox<TContext>(this WebApplicationBuilder)`:** registers the
    options, `IOutbox`, the signal, `IAmazonEventBridge`, `IEventBusClient` and the publisher.
  - Makes the backoff half of T007 pass.
- [X] T016 Move `backend/services/identity/TeamPulse.Identity.Tests/Integration/PostgresFixture.cs`
  to `Testing/PostgresContainerFixture.cs` (the xUnit v3 assembly fixture, one container) and
  `Testing/TestDatabase.cs` (`CreateAsync(prefix)`, one database per test class) (research R15).
  Update `IdentityFactory` and Identity's assembly fixture registration. Identity's tests still
  pass.
- [X] T017 [P] Add the event test helpers to `Testing/`:
  - **`RecordingEventBus.cs`:** an `IEventBusClient` that records every entry, can fail every
    call, fail selected entries with an error code, or recover, and offers
    `WaitForAsync(predicate, timeout)`.
  - **`ContractSchema.LoadEventSchema(name)`:** reads `contracts/events/<name>.schema.json`, wraps
    it into an in-memory OpenAPI 3.1 document under `components/schemas`, and exposes `XSource`,
    `XDetailType` and `XSchemaVersion`. Extend the shape checker for `format: date`.
  - **`EventAssertions.AssertEventMatchesContract(BusEntry)`:** checks `Detail` against
    `envelope.schema.json` and the event schema named by `DetailType`, and `Source` against
    `x-source`.
  - Confirm that Microsoft.OpenApi 2.13 keeps `x-` keywords and `format: date` under 3.1, and
    record the outcome in research.md R18. Makes T009 pass.
- [X] T018 [P] In `Testing/ServiceConformanceTests.cs`, add
  `protected virtual IReadOnlySet<string> PendingOperationIds => empty`. The comparison skips the
  contract operations whose `operationId` is in the set, and fails if a pending operation is
  already served, so the list can't go stale.
  - Override it in `Habit.Tests/ConformanceTests.cs` with all six Habit operation IDs.
  - Override it in `Tracking.Tests/ConformanceTests.cs` with both Tracking operation IDs.
- [X] T019 [P] Add `Testing/SensitiveValueScan.cs`, generalised from slice 3's `IdentityFactory`
  log scan (research R15). It collects sensitive strings that a test registers, and
  `AssertClean(IEnumerable<CapturedLog>, IEnumerable<BusEntry>)` fails, naming the entry and never
  the value, when any captured log entry or recorded event contains one.
- [X] T020 Implement `infra/local/event-dispatcher/src/recent-events.ts` (a ring buffer of 500
  accepted entries) and route `GET /_local/events` in `infra/local/event-dispatcher/src/server.ts`.
  `put-events.ts` records each accepted entry with its matched rule names. Follows
  [contracts/dispatcher-local-events.md](contracts/dispatcher-local-events.md), and makes T010
  pass.
- [X] T021 [P] Add the status tokens from [contracts/ui-components.md](contracts/ui-components.md)
  to `frontend/ui-components/src/tokens/tokens.css`. Extend
  `frontend/ui-components/src/tokens/contrast.test.ts` to check every `-text` / background pair at
  4.5:1.
- [X] T022 [P] Create `frontend/ui-components/src/components/tp-status-badge/tp-status-badge.tsx`
  and its `tp-status-badge.spec.tsx` (`@stencil/vitest`): the default labels per status, `label`
  overriding the text, an unknown status rendering as `unlogged`, and the `badge` part.
- [X] T023 Create `frontend/ui-components/src/components/tp-habit-card/tp-habit-card.tsx` and its
  `tp-habit-card.spec.tsx`: the heading as text (an HTML-looking name renders literally), the
  link when `href` is set, the visibility label, the status rendered through `tp-status-badge`, and
  the default and `description` slots. Depends on T022.
- [X] T024 Add preview entries for every status of both components to
  `frontend/ui-components/src/index.html`, and regenerate `src/components.d.ts` and
  `src/svelte-elements.d.ts` with `npm run build -w @teampulse/ui-components`. Depends on T023.
- [X] T025 [P] Create the app helpers, each with a Vitest file in `frontend/web/src/tests/`:
  - **`frontend/web/src/lib/activity-types.ts`:** a label map
    `Record<ActivityType, string>` over the generated type, from `data-model.md` §4
    `ActivityType`.
  - **`frontend/web/src/lib/dates.ts`:** `localToday()` and `loggableDays(createdAt, today)`, the
    exact app-side window of research R12 (`data-model.md` §9 `AppHabitState`). Tests cover
    midnight, month and year ends, and a habit created today.
  - **`frontend/web/src/lib/url-filters.ts`:** reading and writing filter state from and to
    `URLSearchParams`, with repeatable `status`, unknown values falling back to defaults, and
    default values left out of the URL.
- [X] T026 [P] Extend `frontend/web/src/lib/api/client.ts`:
  - Add `habitApi` (six operations) and `trackingApi` (two operations), typed from the generated
    files.
  - Add `ApiProblem.isUnavailable` (status `503`).
  - Export the types `Habit`, `HabitPage`, `TeamHabit`, `TeamHabitPage`, `ActivityEntry`,
    `ActivityEntryPage`, `ActivityType`, `Visibility`, `HabitStatus` and `EntryStatus`.
  - Add client tests for the repeatable `status` query and the 503 mapping.
- [X] T027 [P] Add "Habits" (`/habits`) for every role in `frontend/web/src/lib/navigation.ts`, as
  [contracts/web-routes.md](contracts/web-routes.md) lists, and update its navigation test.

**Checkpoint**: the foundation is ready. `dotnet test` and the Node tests pass, Identity behaves as
before, and the Habit and Tracking conformance tests pass with every operation pending.

---

## Phase 3: User Story 1 - Create and manage my habits (Priority: P1) 🎯 MVP

**Goal**: members create private or team-shared habits, find them with search and filters, edit
them and archive them. `HabitCreated` and `HabitArchived` reach the event bus through the outbox.

**Independent Test**: sign in, create one private and one team-shared habit, and check that both
are listed with the right type and visibility. Edit one and archive the other, and check that the
filters and the search find the right habits. The dispatcher shows `HabitCreated` twice and
`HabitArchived` once, with no names (quickstart step 2).

### Tests for User Story 1

- [X] T028 [P] [US1] Write `Habit.Tests/Unit/HabitTests.cs`:
  - **Value objects:** `HabitName`, `HabitDescription`, `ActivityType`, `Visibility` and
    `HabitStatus` accept and refuse exactly what `data-model.md` §1 `Habit.name`,
    `Habit.description`, `Habit.activity_type`, `Habit.visibility` and `Habit.status` allow.
    Empty descriptions become none.
  - **`Habit.Create`:** raises `HabitCreated`.
  - **`Edit`:** works while active or completed, and throws `InvalidTransition` while archived.
  - **`Archive`:** works from active and completed, is a no-op when already archived, and raises
    `HabitArchived` once.
  - **No way to change the activity type:** a reflection check that no public member sets it
    after creation.
- [X] T029 [P] [US1] Write `Habit.Tests/Unit/HabitAccessTests.cs`. Every row of the access table in
  `data-model.md` §1: owner, teammate on a shared active or completed habit, teammate on a private
  or archived habit, and another team. The same answers for every role, including a manager whose
  `managed_team_id` is the habit's team (FR-012).
- [X] T030 [P] [US1] Write `Habit.Tests/Unit/HabitFieldRulesTests.cs`. The Habit rows of
  `data-model.md` §8: `FieldRule.name`, `FieldRule.description`, `FieldRule.activityType` (create,
  and edit's "can't be changed"), `FieldRule.visibility` (create default, edit required),
  `FieldRule.status` (habit status), `FieldRule.q`, the list filters `FieldRule.status` and
  `FieldRule.activityType`, `FieldRule.page` and `FieldRule.pageSize`. Keys are camelCase, and
  malformed query values give field errors, not exceptions.
- [X] T031 [US1] Create the Habit test harness in `Habit.Tests/Integration/`:
  - **`HabitFactory.cs`:** a `TeamPulseFactory<Program>` subclass on `TestDatabase` with
    `RecordingEventBus`, a `FixedTimeProvider`, captured logs, `SensitiveValueScan` (run on
    disposal), `AssertMatchesContract` and `AssertEventMatchesContract`.
    `Outbox__PollIntervalMs` and `Outbox__MaxBackoffMs` are shortened through settings.
  - **`TestMembers.cs`:** builds tokens with `TestTokens` for named members with a chosen `sub`,
    `team_id`, role and `managed_team_id`.
  - Register `PostgresContainerFixture` as the assembly fixture.
- [X] T032 [P] [US1] Write `Habit.Tests/Integration/HabitEndpointTests.cs` (US1 acceptance
  scenarios):
  - **Create:** `201` with `Location`, defaulting to `private`. Field errors for each invalid
    field.
  - **Own list:** newest first. `q` is case-insensitive and treats `%` and `_` literally. Filters
    by `activityType` and repeatable `status`, defaulting to active and completed. Paging.
  - **Read:** the owner gets `ownedByCaller: true`.
  - **Edit:** name, description (cleared by empty) and visibility. A different `activityType`
    gives `400`, an equal one is accepted, and an archived habit gives `409`.
  - **Archive:** active → archived and completed → archived. Repeating it is `200` with no new
    event.
  - **Access:** another member's habit gives `404` for read, edit and status. A teammate gets
    `403` for writes to a shared habit.
  - **Active limit:** the 51st active habit gives `409`, and two simultaneous creates at 49
    leave exactly 50.
  - **Concurrency:** a simultaneous edit and archive end with one `409`.
- [X] T033 [P] [US1] Write `Habit.Tests/Integration/OutboxTests.cs` (FR-022, FR-023, SC-004,
  SC-005, research R15):
  - **Stored with the change:** creating a habit commits the habit and its
    `data-model.md` §3 `OutboxMessage` row together. A save that fails (forced unique violation)
    stores neither.
  - **Timing:** with the bus healthy, the event is recorded on the bus within 10 s.
  - **Outage:** the bus fails every call while 20 habits are created. All 20 are accepted, every
    row's `OutboxMessage.attempts` rises, and after recovery all 20 events arrive within the
    shortened backoff plus a poll.
  - **Restart:** dispose the factory with unpublished rows, start a new factory on the same
    database with a healthy bus, and all rows arrive with their original envelope `eventId`.
  - **Two publishers:** two factories on one database send no row twice.
  - **Retention:** published rows older than 7 days are deleted.
- [X] T034 [P] [US1] Write `Habit.Tests/Integration/HabitEventContractTests.cs`:
  - Every `HabitCreated` and `HabitArchived` entry passes `AssertEventMatchesContract`, with
    `data-model.md` §5 `IntegrationEvent` fields `habitId`, `userId`, `teamId`, `activityType`
    and `visibility` equal to the habit's.
  - The envelope's `correlationId` equals the request's `X-Correlation-ID`, and its
    `traceparent` carries the request's trace ID (FR-027).
  - Edits record no event (FR-021).
- [X] T035 [P] [US1] Write `Habit.Tests/Integration/ActivityTypeListTests.cs` (`data-model.md` §4
  `ActivityType`). The canonical enum in `contracts/openapi/habit.yaml` equals the enums in
  `contracts/openapi/tracking.yaml`, in the four event schemas and in Habit's `ActivityType.All`,
  in the same order.
- [X] T036 [P] [US1] Write `Habit.Tests/Integration/EndpointEnumerationTests.cs` (FR-034). Every
  endpoint under `/api/habits` in `EndpointDataSource` requires authorization, and no route or
  query parameter is named `userId` or `ownerId`.

### Implementation for User Story 1

- [X] T037 [P] [US1] Create the Habit domain's common types in `Habit.Api/Domain/Common/`:
  `DomainException.cs`, `DomainRule.cs` (`InvalidTransition`, `ActiveHabitLimit`) and `Text.cs`,
  following Identity's. Base class library only.
- [X] T038 [P] [US1] Create the value objects in `Habit.Api/Domain/Habits/`:
  - `HabitName.cs` for `data-model.md` §1 `Habit.name`
  - `HabitDescription.cs` for `Habit.description`
  - `ActivityType.cs` for `Habit.activity_type`, with `All` in the `data-model.md` §4
    `ActivityType` order
  - `Visibility.cs` for `Habit.visibility`
  - `HabitStatus.cs` for `Habit.status`

  Makes the value-object part of T028 pass.
- [X] T039 [US1] Create the aggregate in `Habit.Api/Domain/Habits/`: `Habit.cs`, with `Create`,
  `Edit` and `Archive` per the `data-model.md` §1 state transitions. It sets `Habit.updated_at`
  and `Habit.archived_at`, and keeps `Habit.owner_id`, `Habit.team_id` and `Habit.activity_type`
  fixed. Add `IHabitRepository.cs`, plus the domain events `HabitCreated.cs` and
  `HabitArchived.cs` in `Domain/Habits/Events/`. Makes T028 pass.
- [X] T040 [US1] Create the persistence layer in `Habit.Api/Infrastructure/Persistence/`:
  - **`HabitDbContext.cs`:** calls `AddTeamPulseOutbox()`.
  - **`Configurations/HabitConfiguration.cs`:** maps table `habits` with every column of
    `data-model.md` §1: `Habit.id`, `Habit.owner_id`, `Habit.team_id`, `Habit.name`,
    `Habit.description`, `Habit.activity_type`, `Habit.visibility`, `Habit.status`,
    `Habit.created_at`, `Habit.updated_at`, `Habit.completed_on`, `Habit.archived_at`, and
    `Habit.xmin` as the concurrency token. Add the two indexes and the CHECK constraints listed
    there.
  - **`HabitDbContextDesignTimeFactory.cs`.**
  - **Migration:** `dotnet ef migrations add InitialCreate --project services/habit/TeamPulse.Habit.Api --output-dir Infrastructure/Persistence/Migrations`.
    It must create `habits` and `outbox_messages`.
- [X] T041 [US1] Create the infrastructure services:
  - **`Habit.Api/Infrastructure/Repositories/HabitRepository.cs`.**
  - **`Habit.Api/Infrastructure/Queries/HabitQueries.cs`:** the own list from `data-model.md` §1
    "Lists", with the escaped `ILIKE` search.
  - **`Habit.Api/Infrastructure/Persistence/HabitUnitOfWork.cs`**, implementing
    `IHabitUnitOfWork` (T042):
    - drains domain events through the application mapper into `IOutbox`, saves once and pulses
      `OutboxSignal`
    - `AcquireOwnerLockAsync(ownerId)` runs the per-owner advisory lock of research R7
    - maps a unique violation to `DuplicateKeyException`, and `DbUpdateConcurrencyException` to
      a concurrency failure
  - **`Habit.Api/Infrastructure/InfrastructureSetup.cs`:** registers `AddTeamPulsePostgres<HabitDbContext>()`
    and `AddTeamPulseOutbox<HabitDbContext>()`. The database settings are slice 3's, validated by
    the existing database options: `data-model.md` §7 `ConfigurationSetting.name`
    `Database__Host`, `Database__Port`, `Database__Name`, `Database__Username`,
    `Database__Password` (required from this slice) and `Database__SslMode`.
- [X] T042 [US1] Create the application layer in `Habit.Api/Application/`:
  - **`Validation/HabitFieldRules.cs`:** every Habit rule in `data-model.md` §8:
    `FieldRule.name`, `FieldRule.description`, `FieldRule.activityType`, `FieldRule.visibility`,
    `FieldRule.status`, `FieldRule.q`, `FieldRule.page` and `FieldRule.pageSize`. Makes T030 pass.
  - **`HabitAccess.cs`:** the access table of `data-model.md` §1. Makes T029 pass.
  - **`IHabitUnitOfWork.cs`:** what the handlers need from persistence: `SaveAsync` (domain
    events → outbox, one save, signal) and `AcquireOwnerLockAsync(ownerId)`. Infrastructure
    implements it (T041), so `Application/` never references `Infrastructure/` (D16).
  - **`Events/HabitCreatedData.cs`, `Events/HabitArchivedData.cs` and `Events/IntegrationEventMapper.cs`:**
    the `data-model.md` §5 `IntegrationEvent` rows for `HabitCreated` and `HabitArchived`, schema
    version 1, with the fields `IntegrationEvent.habitId`, `IntegrationEvent.userId` (the habit's
    `owner_id`), `IntegrationEvent.teamId` (its `team_id`), `IntegrationEvent.activityType` and
    `IntegrationEvent.visibility` (the value at the time of the event). No name or description.
  - **`HabitLog.cs`:** `data-model.md` §6 `LogEvent.eventName` values `habit_created`,
    `habit_updated` and `habit_status_changed`.
  - **Handlers:** `CreateHabitHandler` (owner lock, then the active count against
    `DomainRule.ActiveHabitLimit`), `ListOwnHabitsHandler`, `GetHabitHandler`,
    `UpdateHabitHandler`, and `SetHabitStatusHandler` (archived only in this story; `completed` is
    added by T066). Each returns `Result<T>`.
  - **`ApplicationSetup.cs`.**
- [X] T043 [US1] Create the API layer in `Habit.Api/Api/`:
  - endpoints for `listOwnHabits`, `createHabit`, `getHabit`, `updateHabit` and `setHabitStatus`
    as in `contracts/openapi/habit.yaml`, with `{habitId:guid}` constraints and query values bound
    as strings
  - request records, and the `Habit` response mapping, with no owner field
  - `HabitEndpoints.cs`
  - wiring in `Habit.Api/Program.cs`

  Remove those five operation IDs from `PendingOperationIds` in `Habit.Tests/ConformanceTests.cs`.
  Makes T032 to T036 pass.
- [X] T044 [US1] Build the habit list page `frontend/web/src/routes/(app)/habits/+page.svelte`
  ([web routes](contracts/web-routes.md)):
  - own habits as `tp-habit-card`s
  - filters `q`, `type`, `status` and `page` as `data-model.md` §9 `AppHabitState`, written to the
    URL with `goto(…, { replace: true, reset: false })` and the search debounced by 250 ms
  - paging, **New habit**, and links to `/habits/team` and `/habits/history`

  Add `frontend/web/src/tests/habits-list.test.ts` for the filter and URL round trip.
- [X] T045 [US1] Build `frontend/web/src/routes/(app)/habits/new/+page.svelte` (the create form,
  with field errors from `400`) and `frontend/web/src/routes/(app)/habits/[habitId]/+page.svelte`:
  - **Owner:** edit form, the activity type shown read-only, and **Archive** with confirmation.
  - **Teammate** (`ownedByCaller: false`): read-only.
  - **`404`:** "This habit doesn't exist or isn't shared with you."

  Add tests in `frontend/web/src/tests/habit-detail.test.ts` for the owner and teammate views and
  the 404 message.

**Checkpoint**: US1 works on its own (quickstart step 2). Habits are stored, and `HabitCreated` and
`HabitArchived` reach the bus.

---

## Phase 4: User Story 2 - Log a day as done or missed (Priority: P1)

**Goal**: owners log each day of an active habit as done or missed, change it within the 7-day
window, and see today's progress on the dashboard. Event Tracking checks every entry with Habit
using the member's own session, and publishes `ActivityLogged`.

**Independent Test**: with one active habit, mark today as done from the dashboard. The entry is
stored, the progress ring moves, and `ActivityLogged` reaches the bus. Change the entry to missed,
and a second event carries `previousStatus: "done"` (quickstart step 3). Needs US1's habits.

### Tests for User Story 2

- [X] T046 [P] [US2] Write `Tracking.Tests/Unit/ActivityEntryTests.cs`. Every row of the
  `data-model.md` §2 state transition table: `ActivityEntry.status`,
  `ActivityEntry.previous_status` and `ActivityEntry.updated_at` after `Log` and `ChangeStatus`.
  The same status is a no-op that returns `false`, raises nothing and keeps `updated_at`.
- [X] T047 [P] [US2] Write `Tracking.Tests/Unit/LoggingWindowTests.cs` (research R12). With
  `utcToday` fixed:
  - `utcToday + 1` and `utcToday − 8` pass, and `utcToday + 2` and `utcToday − 9` fail.
  - A date before the UTC date of the habit's `createdAt` minus 1 fails.
  - A habit created at 23:59 UTC can be logged for its UTC date minus 1.
- [X] T048 [P] [US2] Write `Tracking.Tests/Unit/TrackingFieldRulesTests.cs`. The Tracking rows of
  `data-model.md` §8:
  - `FieldRule.status` (log entry) and `FieldRule.activityDate` (format and real date; the window
    is in T047)
  - the entry-list filters `FieldRule.status` and `FieldRule.activityType`
  - `FieldRule.from` and `FieldRule.to`: defaults `utcToday − 29` and `utcToday + 1`, `to` before
    `from` fails, `to − from` = 365 days passes, and 366 days fails
  - `FieldRule.page` and `FieldRule.pageSize`
- [X] T049 [US2] Create the Tracking test harness in `Tracking.Tests/Integration/`:
  - **`TrackingFactory.cs`:** like `HabitFactory` (T031).
  - **`FakeHabitApi.cs`:** a primary `HttpMessageHandler` for the `HabitClient`. It answers
    scripted `Habit` bodies, `404`, `401` or `500` per habit ID, can delay past
    `HabitApi__TimeoutMs` or refuse to connect, and records each request's `Authorization` header.
  - **`TestMembers.cs`**, and the assembly fixture registration.
- [X] T050 [P] [US2] Write `Tracking.Tests/Integration/LogActivityTests.cs` (US2-1 to US2-4):
  - **First log:** `201`, with `previousStatus: null`.
  - **Change:** `200`, with the previous status set.
  - **Same status:** `200` with no change and no event.
  - **Window:** a date outside the R12 window, and a date before the habit's creation, give `400`
    on `activityDate`.
  - **Type:** the stored `activityType` is Habit's answer, even if the body carries another field.
  - **Concurrency:** two simultaneous first logs of one day leave exactly one entry and never
    return an error. With the same status: exactly one `ActivityLogged`, and the other request is
    a `200` no-op. With different statuses: exactly two events, the second with the first one's
    status as `previousStatus` and the entry holding the second one's status (SC-004).
  - Every response passes `AssertMatchesContract`.
- [X] T051 [P] [US2] Write `Tracking.Tests/Integration/HabitLookupTests.cs` (research R10, FR-017,
  FR-035). Every row of R10's outcome table:
  - `ownedByCaller: false` gives `403`, a completed or archived habit gives `409`, and Habit's
    `404` gives `404`.
  - Habit's `401` gives `401`. A timeout, a refused connection and a `500` each give `503`, with
    nothing stored and one `data-model.md` §6 `LogEvent.eventName` `habit_lookup_failed` with the
    matching `kind`.
  - The request to Habit carries the caller's exact `Authorization` header and the request's
    `X-Correlation-ID`.
- [X] T052 [P] [US2] Write `Tracking.Tests/Integration/ListEntriesTests.cs` and
  `Tracking.Tests/Integration/EntryPrivacyTests.cs` (FR-019, FR-020):
  - **Ordering:** newest day first, then by habit. The default range is the last 30 days.
  - **Filters:** `habitId`, `activityType`, `status`, `from` and `to`, each and combined, and
    paging.
  - **Ranges:** an inverted range and a range with `to − from` = 366 days give `400`.
  - **Privacy:** another member's entries never appear under any filter, including `habitId` set
    to the other member's habit, for every role.
- [X] T053 [P] [US2] Write `Tracking.Tests/Integration/ActivityLoggedEventTests.cs`:
  - Every `ActivityLogged` entry passes `AssertEventMatchesContract`, with the `data-model.md` §5
    `IntegrationEvent` fields equal to the stored entry, `previousStatus: null` on creation, and
    the old status after a change.
  - Correlation and trace match the request (FR-027).
  - An entry and its outbox row commit together, and the event reaches the bus within 10 s
    (SC-004).
  - **Bus outage** (SC-005, for Tracking's own outbox wiring): the bus fails every call while
    10 days are logged across two habits. Every `PUT` succeeds, and after recovery all 10 events
    arrive within the shortened backoff plus a poll, each once. Restart and two publishers are
    covered by the shared publisher in T033.
- [X] T054 [P] [US2] Write `Tracking.Tests/Integration/ActivityTypeListTests.cs` (Tracking's
  `ActivityType.All` equals the canonical enum in `habit.yaml`) and
  `Tracking.Tests/Integration/EndpointEnumerationTests.cs` (as T036, under `/api/tracking`).

### Implementation for User Story 2

- [X] T055 [P] [US2] Create the Tracking domain:
  - `Tracking.Api/Domain/Common/` (`DomainException.cs`, `DomainRule.cs`, `Text.cs`)
  - `Tracking.Api/Domain/Entries/EntryStatus.cs`, for `data-model.md` §2 `ActivityEntry.status`
    and `ActivityEntry.previous_status`
  - `Tracking.Api/Domain/Entries/ActivityType.cs`, for `ActivityEntry.activity_type` with the
    `data-model.md` §4 `ActivityType` list
- [X] T056 [US2] Create the aggregate and rules in `Tracking.Api/Domain/Entries/`:
  - **`ActivityEntry.cs`:** `Log` and `ChangeStatus` per the `data-model.md` §2 transitions. It
    sets `ActivityEntry.status`, `ActivityEntry.previous_status`, `ActivityEntry.created_at` and
    `ActivityEntry.updated_at`, and keeps `ActivityEntry.owner_id`, `ActivityEntry.team_id`,
    `ActivityEntry.habit_id`, `ActivityEntry.activity_type` and `ActivityEntry.activity_date`
    fixed.
  - **`Events/ActivityEntryChanged.cs`.**
  - **`LoggingWindow.cs`:** the pure policy of research R12.
  - **`IActivityEntryRepository.cs`.**

  Makes T046 and T047 pass.
- [X] T057 [US2] Create the persistence layer in `Tracking.Api/Infrastructure/Persistence/`:
  - **`TrackingDbContext.cs`:** calls `AddTeamPulseOutbox()`.
  - **`Configurations/ActivityEntryConfiguration.cs`:** maps table `activity_entries` with every
    column of `data-model.md` §2: `ActivityEntry.id`, `ActivityEntry.owner_id`,
    `ActivityEntry.team_id`, `ActivityEntry.habit_id`, `ActivityEntry.activity_type`,
    `ActivityEntry.activity_date`, `ActivityEntry.status`, `ActivityEntry.previous_status`,
    `ActivityEntry.created_at`, `ActivityEntry.updated_at`, and `ActivityEntry.xmin` as the
    concurrency token. Add the unique `(habit_id, activity_date)` index, the history index and the
    CHECK constraints.
  - **Design-time factory.**
  - **Migration:** `dotnet ef migrations add InitialCreate --project services/tracking/TeamPulse.Tracking.Api --output-dir Infrastructure/Persistence/Migrations`.
- [X] T058 [US2] Create the infrastructure services:
  - **`Tracking.Api/Infrastructure/Repositories/ActivityEntryRepository.cs`.**
  - **`Tracking.Api/Infrastructure/Queries/EntryQueries.cs`:** the `data-model.md` §2 "Lists"
    query, always `owner_id = sub`.
  - **`Tracking.Api/Infrastructure/Persistence/TrackingUnitOfWork.cs`**, implementing
    `ITrackingUnitOfWork` (T060): domain events → mapper → `IOutbox`, one save, signal, conflict
    mapping.
  - **`Tracking.Api/Infrastructure/InfrastructureSetup.cs`:** registers
    `AddTeamPulsePostgres<TrackingDbContext>()` and `AddTeamPulseOutbox<TrackingDbContext>()`, with
    the same `data-model.md` §7 `ConfigurationSetting.name` `Database__*` settings as T041.
- [X] T059 [US2] Create the Habit lookup (research R10):
  - **`Tracking.Api/Application/Habits/IHabitLookup.cs` and `HabitLookupResult.cs`:** found
    (activity type, status, created at, owned by caller), not found, unauthorized, unavailable
    (kind).
  - **`Tracking.Api/Infrastructure/Habits/HabitApiOptions.cs`:** with a validator for
    `data-model.md` §7 `ConfigurationSetting.name` `HabitApi__BaseUrl` and `HabitApi__TimeoutMs`.
  - **`Tracking.Api/Infrastructure/Habits/HabitClient.cs`:** a typed `HttpClient` that forwards
    the caller's `Authorization` header from `IHttpContextAccessor`, reads only `ownedByCaller`,
    `status`, `activityType` and `createdAt`, applies the timeout, and never retries.
- [X] T060 [US2] Create the application layer in `Tracking.Api/Application/`:
  - **`Validation/TrackingFieldRules.cs`:** the Tracking rules in `data-model.md` §8:
    `FieldRule.status`, `FieldRule.activityDate`, `FieldRule.activityType`, `FieldRule.from`,
    `FieldRule.to`, `FieldRule.page` and `FieldRule.pageSize`. Makes T048 pass.
  - **`ITrackingUnitOfWork.cs`:** `SaveAsync` (domain events → outbox, one save, signal), with
    duplicate-key and concurrency failures surfaced for the retry. Infrastructure implements it
    (T058).
  - **`Events/ActivityLoggedData.cs` and `Events/IntegrationEventMapper.cs`:** the `data-model.md`
    §5 `IntegrationEvent` row for `ActivityLogged`, schema version 1, with the fields
    `IntegrationEvent.activityId` (the entry's `id`), `IntegrationEvent.habitId`,
    `IntegrationEvent.userId` and `IntegrationEvent.teamId` (the entry's `owner_id` and
    `team_id`), `IntegrationEvent.activityType`, `IntegrationEvent.status`,
    `IntegrationEvent.previousStatus` (written as `null` for a new entry) and
    `IntegrationEvent.activityDate` (`YYYY-MM-DD`).
  - **`TrackingLog.cs`:** `data-model.md` §6 `LogEvent.eventName` values `activity_logged` and
    `habit_lookup_failed`.
  - **`LogActivityHandler.cs`:** field rules, then the lookup mapped to `404`, `403`, `409`, `401`
    or `503`, then the window, then load-or-create. It retries the whole use case once on a
    duplicate key or concurrency failure, and returns whether the entry was created.
  - **`ListEntriesHandler.cs`.**
  - **`ApplicationSetup.cs`.**
- [X] T061 [US2] Create the API layer in `Tracking.Api/Api/`:
  - the endpoints `logActivity` (`201` on create, `200` otherwise) and `listEntries`, as in
    `contracts/openapi/tracking.yaml`, with `{habitId:guid}` and the date bound as a string
  - request records, and the `ActivityEntry` mapping
  - wiring in `Tracking.Api/Program.cs`, including `AddHttpClient<HabitClient>`

  Delete the `PendingOperationIds` override from `Tracking.Tests/ConformanceTests.cs`. Makes T049
  to T054 pass.
- [X] T062 [US2] Add the day strip to `frontend/web/src/routes/(app)/habits/[habitId]/+page.svelte`:
  - `loggableDays(createdAt, localToday())` from `dates.ts`, each day's `tp-status-badge` from
    `trackingApi.listEntries({ habitId, from, to })`, and **Done** / **Missed** controls that call
    `logActivity` and show the stored status.
  - `503` keeps the old status and shows "Couldn't save. Try again." with **Retry**.
  - `409` shows the detail and reloads the habit.

  Extend `frontend/web/src/tests/habit-detail.test.ts`.
- [X] T063 [US2] Add "Today" to the dashboard, `frontend/web/src/routes/(app)/+page.svelte`:
  - the active habits (`habitApi.listOwnHabits({ status: ['active'] })`, every page) and today's
    entries (`trackingApi.listEntries({ from: today, to: today })`)
  - a `tp-habit-card` per habit, with today's badge and **Done** / **Missed** buttons
  - `tp-progress-ring` bound to the `data-model.md` §9 `AppHabitState` `progress` derivation,
    replacing the weekly placeholder
  - an empty state linking to `/habits/new`

  Add `frontend/web/src/tests/dashboard.test.ts` for the count with 0, 1 and several habits, for a
  `done` entry today whose habit is no longer active (not counted, so the ring stays at or below
  100%), and for the retry message.

**Checkpoint**: US2 works on top of US1 (quickstart steps 3 and 8). Entries are stored once per
day, `ActivityLogged` reaches the bus, and an unreachable Habit gives a clean `503`.

---

## Phase 5: User Story 3 - Mark a whole habit as completed (Priority: P1)

**Goal**: owners complete an active habit for good. It stops accepting entries, keeps its history,
and `HabitCompleted` reaches the bus.

**Independent Test**: complete an active habit. Its status is completed, logging a new day for it
is refused with `409`, and `HabitCompleted` reaches the bus (quickstart step 4).

### Tests for User Story 3

- [X] T064 [P] [US3] Extend `Habit.Tests/Unit/HabitTests.cs` with `Complete`, per the `data-model.md`
  §1 state transitions:
  - active → completed sets `Habit.completed_on` to the given UTC date and raises
    `HabitCompleted`.
  - completed → completed is a no-op.
  - Archived → completed throws `InvalidTransition`.
  - completed → archived keeps `Habit.completed_on`.
- [X] T065 [P] [US3] Write `Habit.Tests/Integration/CompleteHabitTests.cs`:
  - `{"status":"completed"}` gives `200` with `completedOn`. Repeating it gives `200` with no new
    event.
  - `{"status":"active"}` gives `400`. Completing an archived habit gives `409`.
  - A teammate gets `403`, and anyone else `404`.
  - `HabitCompleted` passes `AssertEventMatchesContract`, with the `data-model.md` §5
    `IntegrationEvent` fields `habitId`, `userId`, `teamId` and `activityType`.

  (Tracking's `409` for a completed habit is covered by T051.)

### Implementation for User Story 3

- [X] T066 [US3] Add the completion path:
  - **`Habit.Complete(today)` in `Habit.Api/Domain/Habits/Habit.cs`:** sets `data-model.md` §1
    `Habit.status` and `Habit.completed_on`.
  - **`Habit.Api/Domain/Habits/Events/HabitCompleted.cs`.**
  - **`Habit.Api/Application/Events/HabitCompletedData.cs`**, plus its case in
    `IntegrationEventMapper.cs`: the `data-model.md` §5 `IntegrationEvent` row for
    `HabitCompleted`, schema version 1, with `IntegrationEvent.habitId`,
    `IntegrationEvent.userId`, `IntegrationEvent.teamId` and `IntegrationEvent.activityType`, and
    no date (consumers use the envelope's `occurredAt`).
  - **`SetHabitStatusHandler`:** accepts `completed`.

  Makes T064 and T065 pass.
- [X] T067 [US3] In `frontend/web/src/routes/(app)/habits/[habitId]/+page.svelte`:
  - add **Mark completed** with confirmation
  - show the completion date
  - make the day strip read-only for completed and archived habits

  On `/habits`, completed habits show their badge. Extend `frontend/web/src/tests/habit-detail.test.ts`.

**Checkpoint**: the walkthrough's "create Activity → mark it missed / done / completed" works end
to end (SC-002).

---

## Phase 6: User Story 4 - See my activity history (Priority: P2)

**Goal**: members review their own entries with reactive activity-type, status, habit and
date-range filters kept in the URL.

**Independent Test**: log several days across two habits of different types. Each filter, and
their combination, shows exactly the matching entries with habit names, and a reload restores the
view (quickstart step 5). The list operation and its privacy tests landed in US2 (T052, T061).

### Tests for User Story 4

- [X] T068 [P] [US4] Write `frontend/web/src/tests/history.test.ts`:
  - The habit-name join over all three statuses, including archived and completed habits, and
    every page.
  - The filter and URL round trip for `type`, `status`, `habit`, `from`, `to` and `page`.
  - The inverted-range message from a `400`.
  - The default range of the last 30 days.

### Implementation for User Story 4

- [X] T069 [US4] Build `frontend/web/src/routes/(app)/habits/history/+page.svelte`:
  - each row: day, habit name, activity type label and `tp-status-badge`
  - the filters as `data-model.md` §9 `AppHabitState` (`filters`, plus the `habitNames` map
    loaded once), with the habit filter's options from the same list
  - paging, and field messages for an invalid range

  Makes T068 pass.

**Checkpoint**: US4 works (quickstart step 5).

---

## Phase 7: User Story 5 - See my team's shared habits (Priority: P3)

**Goal**: members see their teammates' shared habits (name, description, type, status) and never a
private habit, an archived one, another team's, or anyone's entries. Managers and administrators
get nothing beyond what any teammate gets.

**Independent Test**: A creates a shared and a private habit. B, in the same team, sees only the
shared one, with no entries and no owner. C, in another team, and a manager or administrator who
isn't in A's team, see neither (quickstart step 6).

### Tests for User Story 5

- [X] T070 [P] [US5] Write `Habit.Tests/Integration/TeamHabitsTests.cs` (US5 acceptance
  scenarios):
  - **What's listed:** teammates' `team-shared` habits that are active or completed, newest first,
    with `q` and `activityType` filters and paging.
  - **What's never listed:** the caller's own habits, private habits, archived habits and other
    teams' habits.
  - **Changes:** after the owner switches a habit to private, or archives it, it disappears.
  - Every body passes `AssertMatchesContract` (`TeamHabitPage`, no owner field).
- [X] T071 [P] [US5] Write `Habit.Tests/Integration/HabitAccessMatrixTests.cs` (FR-034, SC-006):
  - **Actors:** owner, teammate, member of another team, a manager whose managed team is the
    owner's team but who belongs elsewhere, and an administrator from another team.
  - **Habits:** a private habit, a shared active habit, a shared completed habit and a shared
    archived habit.
  - **Operations:** `getHabit`, `updateHabit`, `setHabitStatus`, `listOwnHabits` and
    `listTeamHabits`.

  Each cell asserts the status from the `data-model.md` §1 access table. The lists must never
  contain a habit the actor can't read.

### Implementation for User Story 5

- [X] T072 [US5] Add the team list:
  - the `data-model.md` §1 "Lists" team query (with `Habit.team_id`, `Habit.visibility`,
    `Habit.status` and `Habit.owner_id` as given there) to `Habit.Api/Infrastructure/Queries/HabitQueries.cs`
  - `Habit.Api/Application/ListTeamHabitsHandler.cs`
  - the `listTeamHabits` endpoint at `/api/habits/team`, with the `TeamHabit` mapping

  Delete the `PendingOperationIds` override from `Habit.Tests/ConformanceTests.cs`. Makes T070 and
  T071 pass.
- [X] T073 [US5] Build `frontend/web/src/routes/(app)/habits/team/+page.svelte`: read-only
  `tp-habit-card`s with `q`, `type` and `page` filters in the URL ([web routes](contracts/web-routes.md)),
  and an empty state explaining that teammates haven't shared any habits. Add
  `frontend/web/src/tests/team-habits.test.ts`.

**Checkpoint**: every story works on its own. The privacy matrix passes for every role.

---

## Phase 8: Polish & cross-cutting concerns

**Purpose**: the stack-level checks, the documentation and the final verification (FR-038,
SC-002, SC-003, SC-007).

- [X] T074 [P] Write the `habits` smoke check in `infra/local/smoke/src/checks/habits.ts` and add it
  to `CHECK_NAMES` in `infra/local/smoke/src/registry.ts` (research R15). Through the gateway:
  1. Two users in `Smoke Checks` (registered with slice 3's helpers in
     `infra/local/smoke/src/identity-client.ts`) create a private and a shared habit named
     `smoke-habit-<random>`.
  2. One logs today done, then missed, then completes the habit. The teammate sees only the
     shared habit and gets `403` logging against it.
  3. Each step sends its own `X-Correlation-ID`. Within 10 s, `GET http://event-dispatcher:8080/_local/events?correlationId=…`
     returns `HabitCreated`, `ActivityLogged` (with `previousStatus: "done"` on the change) and
     `HabitCompleted`.
  4. No event detail contains a marked name, and no Loki entry does either (SC-004, SC-007).
- [X] T075 [P] Write the `habits-load` smoke check in `infra/local/smoke/src/checks/habits-load.ts`
  and add it to `NAMED_ONLY_CHECK_NAMES`. It registers 50 users, each creates a habit, then all 50
  log today at once. It reports the p50 and p95, and fails when the p95 is 2 s or more (SC-003).
- [X] T076 [P] Write `Habit.Tests/Integration/LogPrivacyTests.cs` and
  `Tracking.Tests/Integration/LogPrivacyTests.cs`. Each runs one full flow with explicit
  assertions that no captured log entry and no recorded event contains the habit names,
  descriptions or tokens used (SC-007). This is on top of every factory's disposal scan. Each
  also asserts that every captured `data-model.md` §6 `LogEvent.eventName` entry of its service
  carries exactly the fields listed there, so no `activityType`, `visibility` or `status` appears
  in a log (constitution Principle I).
- [X] T077 [P] Update `README.md`:
  - a "Habits and activity logging" section
  - the walkthrough steps "create Activity → mark it missed / done / completed → history"
  - how to inspect events with `GET /_local/events`
  - the new smoke checks
  - the Habit and Tracking API docs links
- [X] T078 [P] Update `CLAUDE.md`:
  - "Repository status" for slice 4
  - the `AWSSDK.EventBridge` pin
  - the `dotnet ef migrations add` commands for Habit and Tracking
  - the `habits` and `habits-load` smoke checks
  - the dispatcher's local inspection endpoint
- [X] T079 Run the full verification and record the results in research.md R18:
  - `dotnet build` and `dotnet test`
  - `npm run build`, `npm run lint` and `npm test`
  - `docker compose up -d --wait --build`, then `smoke all` and `smoke habits-load`, with the
    measured p95
  - quickstart steps 1–11, including the bus outage (step 7) and the stopped Habit (step 8)
  - gitleaks over the files git would commit

  Confirm `dotnet ef migrations has-pending-model-changes` reports nothing for Habit, Tracking and
  Identity.

---

## Dependencies & Execution Order

### Phase dependencies

- **Setup (Phase 1):** no dependencies.
- **Foundational (Phase 2):** depends on Setup. It blocks every story.
- **US1 (Phase 3):** depends on Foundational.
- **US2 (Phase 4):** depends on Foundational. It needs US1's Habit API for real use, but its tests
  use `FakeHabitApi`, so the backend can be built in parallel with US1. The app tasks (T062, T063)
  need US1's pages (T045).
- **US3 (Phase 5):** depends on US1 (aggregate and status handler). Its app task extends T062's
  page.
- **US4 (Phase 6):** depends on US2 (the list operation, T061) and on US1's habit list for names.
- **US5 (Phase 7):** depends on US1 (aggregate, access rule, queries).
- **Polish (Phase 8):** depends on every story.

### User story dependencies

```text
Setup → Foundational ─┬─► US1 ─┬─► US3
                      │        ├─► US5
                      │        └─► (US2 app pages)
                      └─► US2 backend ─► US2 app ─► US4
                                                     └─► Polish (after all)
```

### Within each story

- Tests first. They fail until the implementation lands.
- Domain before infrastructure, infrastructure before application, application before API, API
  before app pages.
- Remove the story's operations from `PendingOperationIds` in the same task that adds their
  endpoints.

### Parallel opportunities

- **Setup:** T002, T003 and T004 run in parallel after T001.
- **Foundational tests:** T005–T010 all run in parallel.
- **Foundational implementation:** T012, T017, T018, T019, T021, T022, T025, T026 and T027 run in
  parallel. T013 → T014 → T015 are sequential (one folder, building on each other). T016 follows
  T001. T023 → T024 follow T022.
- **US1:** T028, T029 and T030 run in parallel, then T031, then T032–T036 in parallel. On the
  implementation side, T037 and T038 run in parallel.
- **US2:** T046, T047 and T048 run in parallel, then T049, then T050–T054 in parallel. US2's
  backend (T046–T061) can run alongside US1's.
- **US5:** T070 and T071 in parallel.
- **Polish:** T074–T078 in parallel.

---

## Parallel Example: User Story 1

```bash
# Unit tests together:
Task: "Write Habit.Tests/Unit/HabitTests.cs (value objects, Create, Edit, Archive)"
Task: "Write Habit.Tests/Unit/HabitAccessTests.cs (data-model.md §1 access table)"
Task: "Write Habit.Tests/Unit/HabitFieldRulesTests.cs (data-model.md §8 Habit rows)"

# After the harness (T031), integration tests together:
Task: "Write Habit.Tests/Integration/HabitEndpointTests.cs"
Task: "Write Habit.Tests/Integration/OutboxTests.cs"
Task: "Write Habit.Tests/Integration/HabitEventContractTests.cs"
Task: "Write Habit.Tests/Integration/ActivityTypeListTests.cs"
Task: "Write Habit.Tests/Integration/EndpointEnumerationTests.cs"
```

## Parallel Example: User Story 2

```bash
Task: "Write Tracking.Tests/Unit/ActivityEntryTests.cs"
Task: "Write Tracking.Tests/Unit/LoggingWindowTests.cs"
Task: "Write Tracking.Tests/Unit/TrackingFieldRulesTests.cs"
# then, after T049:
Task: "Write Tracking.Tests/Integration/LogActivityTests.cs"
Task: "Write Tracking.Tests/Integration/HabitLookupTests.cs"
Task: "Write Tracking.Tests/Integration/ListEntriesTests.cs and EntryPrivacyTests.cs"
Task: "Write Tracking.Tests/Integration/ActivityLoggedEventTests.cs"
```

---

## Implementation Strategy

### MVP first (User Story 1)

1. Phase 1: Setup.
2. Phase 2: Foundational. The outbox, the shared results and the fixtures block everything.
3. Phase 3: US1.
4. **Stop and validate:** quickstart step 2. Habits are stored and announced on the bus.

### Incremental delivery

1. Setup + Foundational → the foundation is ready.
2. US1 → habits (MVP).
3. US2 → logging and the dashboard. This is the platform's first activity event, and slice 5
   builds on it.
4. US3 → completion. The walkthrough is complete (SC-002).
5. US4 → history.
6. US5 → the team's shared habits.
7. Polish → smoke checks, docs, the measured p95.

### Notes

- Commit only when the user asks (CLAUDE.md). Auto-commit is disabled.
- If a decision changes during implementation, record it in research.md R18 "Implementation
  findings". If it touches the system design, update the decision log first.
