---

description: "Task list for the Event Pipeline and Streaks slice"
---

# Tasks: Event Pipeline and Streaks

**Input**: design documents in `specs/004-event-pipeline-streaks/`: [plan.md](plan.md),
[spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/) and [quickstart.md](quickstart.md). The canonical contracts were written
in the plan phase:
- [`contracts/openapi/tracking.yaml`](../../contracts/openapi/tracking.yaml): `getStreak`, `listStreaks`
- [`contracts/events/streak-updated.schema.json`](../../contracts/events/streak-updated.schema.json)
- [`contracts/events/routing.json`](../../contracts/events/routing.json): the first rule

**Tests**: included, because the spec requires them (FR-015, FR-027, FR-028, SC-002, SC-003,
SC-006, SC-007) and the constitution's quality gates need unit, contract and authorization tests.
Within each phase, write the test tasks first and confirm they fail until the implementation lands.

**Contract test**: Tracking's `ConformanceTests` compares the whole contract with the served
document. T017 lists `getStreak` and `listStreaks` as pending, and T032 removes the override
when both are served. `dotnet test` stays green at every checkpoint.

**Response and event shapes**: every Tracking integration test that checks a response body also
checks it with the factory's `AssertMatchesContract`. Every event a Node test captures is checked
against `envelope.schema.json` and its event schema with the shared module's validator (T010).

**Organization**: tasks are grouped by user story (US1–US4 in spec.md). Versions come from research
R1. Pin .NET packages only in `Directory.Packages.props`, and Node packages with exact versions in
each workspace's `package.json`.

**Field rules**: `data-model.md` is the canonical source for every item attribute, rule, event
field, log event and setting. Tasks cite it as `data-model.md` §N `Entity.field` instead of
repeating the constraints.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US4 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **Event Tracking service:** `backend/services/tracking/TeamPulse.Tracking.Api/`, called
  `Tracking.Api/` below
- **Event Tracking tests:** `backend/services/tracking/TeamPulse.Tracking.Tests/`, called
  `Tracking.Tests/` below
- **Streak rules:** `backend/services/tracking/streak-rules/`
- **Shared consumer module:** `backend/lambdas/shared/`, called `shared/` below
  (`@teampulse/lambda-shared`)
- **Streak processor:** `backend/lambdas/streak-processor/`, called `streak-processor/` below
  (`@teampulse/streak-processor`)
- **Dispatcher:** `infra/local/event-dispatcher/`, called `dispatcher/` below
- **App:** `frontend/web/`. **Library:** `frontend/ui-components/`
- **Local infrastructure:** `infra/local/` and `compose.yaml`

Run `dotnet` commands from `backend/` and npm commands from the repository root. On this machine
Docker runs inside WSL: run `docker …` as
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" -- docker …`. The .NET and Node
integration tests need Docker (CLAUDE.md, `dotnet test`).

Every C# file follows the CLAUDE.md conventions: XML documentation, regions in the fixed order,
one top-level type per file, and explicit constructors with `private readonly` fields. Node code
uses erasable TypeScript only (no enums, explicit `.ts` import extensions), like the dispatcher.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: the pins, the two new workspaces, and the local configuration that the dispatcher,
the processor and Tracking need (research R1, R9, R10, R12, R15).

- [X] T001 Add the .NET pins and references (research R1):
  - Add `AWSSDK.DynamoDBv2` `4.0.110.3` and `Testcontainers.DynamoDb` `4.16.0` to
    `backend/Directory.Packages.props`.
  - Reference `AWSSDK.DynamoDBv2` from `Tracking.Api/TeamPulse.Tracking.Api.csproj`, and
    `Testcontainers.DynamoDb` from
    `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/TeamPulse.BuildingBlocks.Testing.csproj`.
  - Confirm with `dotnet build` that `AWSSDK.Core` still resolves to one version under
    warnings-as-errors. Record the outcome in research.md as a new R17 "Implementation findings".
- [X] T002 [P] Create the two Lambda workspaces (research R12):
  - Add `backend/lambdas/shared` and `backend/lambdas/streak-processor` to `workspaces` in the
    root `package.json`.
  - Create `backend/lambdas/shared/package.json`: name `@teampulse/lambda-shared`, `type: module`,
    `exports` → `./src/index.ts`, scripts `test` (`node --test "test/**/*.test.ts"`) and `lint`
    (`tsc --noEmit -p tsconfig.json`).
    - Dependencies: `@aws-sdk/client-dynamodb`, `@aws-sdk/lib-dynamodb`,
      `@aws-sdk/client-eventbridge` and `@aws-sdk/client-sqs` at `3.1169.0`, `ajv` `8.20.0`,
      `ajv-formats` `3.0.1`, `@opentelemetry/api` `1.10.0`.
    - Dev dependency: `@types/node` `26.6.6`.
  - Create `backend/lambdas/streak-processor/package.json`: name `@teampulse/streak-processor`,
    `exports` → `./src/handler.ts`, the same scripts.
    - Dependencies: `@teampulse/lambda-shared` (workspace), `@aws-sdk/lib-dynamodb` `3.1169.0`.
    - Dev dependencies: `testcontainers` `12.2.1`, `@types/node` `26.6.6`.
  - Add a `tsconfig.json` to each, extending `../../../tsconfig.base.json` like
    `dispatcher/tsconfig.json`, with `include: ["src", "test"]` and `resolveJsonModule`.
  - Run `npm install` to update `package-lock.json`. Then check that `npm run lint` and `npm test`
    reach both workspaces, using placeholder `src/index.ts`, `src/handler.ts` and one trivial test
    each.
- [X] T003 [P] Prepare the dispatcher's package and image (research R2, R11, R12):
  - In `dispatcher/package.json`, add:
    - `@teampulse/streak-processor` (workspace)
    - `@aws-sdk/client-dynamodb` and `@aws-sdk/client-sqs` `3.1169.0`
    - `@opentelemetry/api` `1.10.0`
    - `@opentelemetry/sdk-trace`, `@opentelemetry/context-async-hooks`,
      `@opentelemetry/resources` and `@opentelemetry/sdk-logs` `3.1.1`
    - `@opentelemetry/exporter-trace-otlp-http` and `@opentelemetry/exporter-logs-otlp-http`
      `0.301.2`
    - `@opentelemetry/semantic-conventions` `1.45.0`
  - In `dispatcher/Dockerfile`:
    - Copy the two new workspace manifests before `npm ci`, and install with
      `--workspace @teampulse/event-dispatcher` (npm installs the workspace dependency's
      dependencies too).
    - Copy `backend/lambdas/shared/src`, `backend/lambdas/streak-processor/src` and
      `infra/local/dynamodb/` into the image, beside the already copied `contracts/events/`.
  - Update `npm install` and confirm the image builds (`docker compose build event-dispatcher`).
- [X] T004 [P] Add the local resource definitions (research R3, R10):
  - `infra/local/dynamodb/tables.json`: one `CreateTable` input for `tracking-streaks`, with keys
    `pk` (HASH, S) and `sk` (RANGE, S), `PAY_PER_REQUEST`, and a top-level
    `"timeToLiveAttribute": "expiresAt"` read by the dispatcher (`data-model.md` table definition,
    §3 `ProcessedEvent.expiresAt`).
  - `infra/local/elasticmq/elasticmq.conf`: `include classpath("application.conf")`,
    `node-address` (`elasticmq`, port 9324) and a `queues { streak-processor-dlq {} }` block.
- [X] T005 Configure the stack in `compose.yaml` with the settings in `data-model.md` §10
  `ConfigurationSetting.name` (depends on T003, T004):
  - **`event-dispatcher`:**
    - `AWS_REGION`, `AWS_ACCESS_KEY_ID=local` and `AWS_SECRET_ACCESS_KEY=local`.
    - The three `AWS_ENDPOINT_URL_*` variables.
    - `EVENT_BUS_NAME`, `STREAK_PROCESSOR_TABLE_NAME` and
      `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL`.
    - `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4318`.
    - `depends_on` `dynamodb-local` and `elasticmq` with `service_healthy`.
    - A `127.0.0.1` `/health` healthcheck in compose (the Dockerfile's `localhost` one tries
      `::1` first, see CLAUDE.md), and the memory limit raised to `192M`.
  - **`elasticmq`:** mount `./infra/local/elasticmq/elasticmq.conf:/opt/elasticmq.conf:ro`.
  - **`tracking`:** `Streaks__ServiceUrl: http://dynamodb-local:8000`. No new `depends_on`.
  - **`.env.example`:** document `DELIVERY_RETRY_ATTEMPTS`, `DELIVERY_RETRY_BASE_DELAY_MS`,
    `INVOKE_TIMEOUT_MS` and `Streaks__TimeoutMs`.

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: the shared plumbing every story uses (research R2, R4, R5, R7, R9, R10, R14):
- the streak rules' specification
- the shared consumer module
- in-process delivery in the dispatcher, with table bootstrap
- the DynamoDB test fixture
- the pending-operations override

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [X] T006 [P] Write the streak rules once (FR-015, research R7):
  - `backend/services/tracking/streak-rules/README.md` states the rules in `data-model.md` §4
    `StreakRules` (run, `latestDoneDate`, `longestStreak`, the processor's `currentStreak`, the
    read's current streak, "changed") and §2's replacement rule for `DayStatus.changedAt` and
    `DayStatus.eventId`.
  - `backend/services/tracking/streak-rules/cases.json` holds every case in §4's minimum list, in
    §4's case format, with `processor` and `read` expectations worked out by hand.
- [X] T007 [P] Write the shared module's tests with in-memory fakes of the DynamoDB document, EventBridge and SQS clients (`send` recorded, failures injectable), in `shared/test/fakes.ts` and `shared/test/consumer.test.ts` ([contracts/consumer-module.md](contracts/consumer-module.md), research R4, R5):
  - **Invalid events:**
    - A wrong EventBridge shape, an envelope failing `envelope.schema.json`, an unaccepted
      triple, `data` failing its schema, or an unknown `schemaVersion`.
    - Expect: one `SendMessage` with the body unchanged and `ErrorCode` `InvalidEvent`
      (`data-model.md` §7 `DeadLetter.ErrorCode`, `DeadLetter.ErrorMessage`), an `event_rejected`
      entry, and the handler resolves.
  - **A new event:** `process` runs once. The transaction holds its writes plus the
    `ProcessedEvent` item with every §3 attribute (`pk`, `sk`, `consumer`, `eventId`,
    `processedAt`, `outcome`, `outgoing`, `expiresAt` = 7 days) and the condition
    `attribute_not_exists(pk)`. `PutEvents` follows, then `sentAt` is set.
  - **An outgoing envelope:** it carries the incoming `correlationId`, a fresh `eventId`, and a
    `traceparent` with the incoming trace ID.
  - **Repeats:**
    - A sent record → no `process`, no publish, outcome `duplicate`.
    - An unsent record → the stored envelopes are published with the same `eventId`s, then
      `sentAt` is set, outcome `republished`.
  - **Two copies at once:** a cancellation on the record's condition → treated as a repeat.
  - **Conflicts:** a cancellation on a consumer condition → `process` runs again, at most 3
    attempts in all, with `consumer_conflict_retry` each time, then the handler rejects.
  - **Publish failure:** `PutEvents` with `FailedEntryCount > 0` → `event_publish_failed` and the
    handler rejects, leaving `sentAt` unset.
  - **Logs:** every entry has the §9 `LogEvent` fields. None contains a `data` value.
- [X] T008 [P] Write the dispatcher's delivery tests ([contracts/dispatcher-delivery.md](contracts/dispatcher-delivery.md), research R2):
  - `dispatcher/test/delivery.test.ts`, with fake handlers and an injected clock:
    - An accepted entry matching a rule reaches its handler as an EventBridge-shaped event with
      every `data-model.md` §7 `Delivery.event` field, after `handlePutEvents` has returned.
    - An unmatched entry reaches no handler.
    - A handler that never settles is abandoned after `INVOKE_TIMEOUT_MS` and logged as
      `event_delivery_failed`.
    - A slow handler delays neither another target's delivery nor the next `PutEvents`.
    - Success logs `event_delivered` (§9).
  - `dispatcher/test/startup.test.ts`:
    - A routing file naming a Lambda with no registered handler is refused.
    - So is a missing `<FUNCTION>_DEAD_LETTER_QUEUE_URL`.
    - Each `data-model.md` §10 dispatcher setting outside its range is refused, with a message
      that names the setting but not its value.
  - `dispatcher/test/local-tables.test.ts`, with a fake DynamoDB client: a missing table is
    created and its TTL turned on, an existing one is left alone, and an unreachable DynamoDB is
    retried until a deadline.
  - `dispatcher/test/routing.test.ts`: the shipped file now loads one rule,
    `activity-logged-to-streak-processor` (`data-model.md` §6 `RoutingRule`).

### Implementation for the foundation

- [X] T009 [P] Implement the module's plumbing (research R4, R9, R11):
  - `shared/src/config.ts`: reads the function-prefixed settings and `EVENT_BUS_NAME`
    (`data-model.md` §10). A missing value throws a message that names the setting.
  - `shared/src/logger.ts`: one JSON object per line on stdout, with the §9 `LogEvent` fields
    plus `traceId` and `spanId`, and `setLogSink` for hosts and tests.
  - `shared/src/tracing.ts`: `parseTraceparent`, and the outgoing `traceparent` (the active
    span's when an SDK is registered, otherwise the incoming one unchanged).
- [X] T010 [P] Implement `shared/src/envelope.ts`:
  - Validate the EventBridge shape, `contracts/events/envelope.schema.json` and the accepted
    triple's `data` schema with ajv 2020 and ajv-formats.
  - Import the schemas as JSON with `with { type: 'json' }` from `../../../../contracts/events/`.
  - Return a typed envelope, or the first problem as a path and message with no values.
  - Export a `validateEvent(source, detailType, envelope)` helper that the tests in T007, T020 and
    T043 use for captured events.
- [X] T011 [P] Implement the AWS-facing pieces:
  - `shared/src/processed-events.ts`: the item builder, the get and the mark-sent update for
    `data-model.md` §3 `ProcessedEvent.pk`, `ProcessedEvent.sk`, `ProcessedEvent.consumer`,
    `ProcessedEvent.eventId`, `ProcessedEvent.processedAt`, `ProcessedEvent.outcome`,
    `ProcessedEvent.outgoing`, `ProcessedEvent.sentAt` and `ProcessedEvent.expiresAt`.
  - `shared/src/publisher.ts`: build the envelope from an `OutgoingEvent`, validate it with T010,
    send `PutEvents` to `EVENT_BUS_NAME`, and fail on any failed entry.
  - `shared/src/dead-letter.ts`: `SendMessage` with the event as the body and the attributes
    `data-model.md` §7 `DeadLetter.RequestID`, `DeadLetter.ErrorCode` (`InvalidEvent` here) and
    `DeadLetter.ErrorMessage`. Logs `dead_letter_send_failed` and rethrows on failure. The
    dispatcher (T050) reuses the same attribute builder.
- [X] T012 Implement `createConsumer` in `shared/src/consumer.ts` and export the public API from `shared/src/index.ts` (depends on T009–T011):
  - The four steps in [contracts/consumer-module.md](contracts/consumer-module.md).
  - The re-run on a consumer-condition cancellation, at most 3 attempts with 50–150 ms jitter.
  - `event_processed` with `outcome` and `published`.
  - Make T007 pass.
- [X] T013 [P] Implement the dispatcher's startup pieces ([contracts/dispatcher-delivery.md](contracts/dispatcher-delivery.md) "Startup"):
  - `dispatcher/src/config.ts`: the §10 dispatcher settings with defaults and ranges.
  - `dispatcher/src/functions.ts`: a map from function name to a lazy `import()` of its handler.
    Empty until T040.
  - `dispatcher/src/local-tables.ts`: read `LOCAL_TABLES_FILE`, `CreateTable` each missing table,
    `UpdateTimeToLive` on `expiresAt`, and retry for up to 60 s.
  - The startup check that every Lambda target in the routing file is registered and has its
    dead-letter queue URL.
- [X] T014 Implement in-process delivery in `dispatcher/src/delivery.ts` and wire it in `dispatcher/src/put-events.ts` and `dispatcher/src/server.ts` (depends on T013):
  - Build the §7 `Delivery.event` and call the handler with a minimal context, after the
    `PutEvents` response is sent.
  - Apply the `INVOKE_TIMEOUT_MS` timeout, and log `event_delivered` or `event_delivery_failed`
    (§9).
  - Retries and dead-lettering come in US3 (T050). Until then a failure is only logged.
  - `server.ts`: steps 1 to 4 of "Startup" run before `listen`, so `/health` is `200` only when
    ready.
  - Replace the slice 2 comment that says nothing is delivered.
  - Make T008 pass.
- [X] T015 [P] Change the routed `ActivityLogged` sample in `infra/local/smoke/src/checks/dispatcher.ts` to an unrouted type (`teampulse.habit` / `HabitCreated`), so the smoke run doesn't leave an unintended dead letter (research R14).
- [X] T016 [P] Add `DynamoDbContainerFixture` in `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/DynamoDbContainerFixture.cs`:
  - DynamoDB Local `amazon/dynamodb-local:3.3.2`, one container per assembly, like
    `PostgresContainerFixture`.
  - `ServiceUrl`, and `CreateTableAsync(prefix)`, which creates a uniquely named table with the
    `tracking-streaks` key schema for one test class.
  - `PutItemsAsync(table, items)`, which seeds items in the `data-model.md` §1 `Streak` format.
- [X] T017 [P] Add a `PendingOperationIds` override listing `getStreak` and `listStreaks` to `Tracking.Tests/ConformanceTests.cs`, so the contract comparison passes until US1 serves both.

**Checkpoint**: the shared module passes its tests. The dispatcher starts with the routing rule
once a handler is registered (T040), creates `tracking-streaks`, and delivers. `dotnet test` and
`npm test` are green, apart from the dispatcher's registration check, which T040 completes.

---

## Phase 3: User Story 1 - See my streak for each habit (Priority: P1) 🎯 MVP

**Goal**: each logged day updates the member's streak asynchronously, and the member sees their
current and longest streak on the dashboard, in the habit list and on the habit page.

**Independent Test**: with the two previous days seeded on the bus (T039), mark today as done.
The dashboard, the list and the habit page show a current and longest streak of 3, and a
`StreakUpdated` reached the bus. Change today to missed: 0 and 2. On a brand-new habit, today and
then yesterday through the API show 1, then 2.

### Tests for User Story 1

- [X] T018 [P] [US1] Write `streak-processor/test/streak-rules.test.ts`: for every case in `backend/services/tracking/streak-rules/cases.json`, `computeStreak` returns the case's `expected.processor` values (`data-model.md` §4 `StreakRules`).
- [X] T019 [P] [US1] Write `Tracking.Tests/Unit/StreakSnapshotCasesTests.cs` and `Tracking.Tests/Unit/StreakDayTests.cs`:
  - For every case in `cases.json`, `StreakSnapshot.CurrentOn(today)` built from
    `expected.processor` returns `expected.read`.
  - `StreakDay` accepts exactly `utcToday − 1` to `utcToday + 1` with an injected
    `TimeProvider`, and rejects malformed or impossible dates (`data-model.md` §8
    `FieldRule.today`).
- [X] T020 [P] [US1] Write `streak-processor/test/handler.integration.test.ts` against DynamoDB Local (`testcontainers`, one table per file created from `infra/local/dynamodb/tables.json`), with a fake EventBridge client:
  - **Three consecutive done days:** a `Streak` item with every `data-model.md` §1 attribute
    (`currentStreak` 3, `longestStreak` 3, `latestDoneDate`, `version` 3), one `DayStatus` item
    per day with every §2 attribute, and three `StreakUpdated` events.
  - **Every captured event:** passes `validateEvent` against `streak-updated.schema.json`
    (FR-027), carries the §5 `IntegrationEvent` fields, and has the incoming `correlationId`.
  - **A fourth day missed:** `currentStreak` 0 and `longestStreak` 3, and one more
    `StreakUpdated`.
  - **A first entry missed:** a `Streak` item with zeros, and no `StreakUpdated` (spec edge case
    "First event for a member").
- [X] T021 [P] [US1] Write `Tracking.Tests/Integration/StreakReadTests.cs`, with a `TrackingFactory` variant using `DynamoDbContainerFixture` (T016) and seeded §1 items:
  - **`getStreak`:**
    - A seeded habit returns its values, with the lapse applied for a `today` after
      `latestDoneDate + 1`.
    - An unseeded habit returns zeros.
  - **`listStreaks`:**
    - Only the caller's items, ordered by `habitId`.
    - Paging (`pageSize` 1–100, `total`).
  - **`today` validation:** missing, malformed and out-of-range values give `400` with
    `errors.today` (`data-model.md` §8 `FieldRule.today`).
  - **Shapes:** every body passes `AssertMatchesContract`.
- [X] T022 [P] [US1] Write `Tracking.Tests/Integration/StreakPrivacyTests.cs` (FR-021, FR-028, SC-006):
  - Member A's seeded habit, read by member B, a manager of A's team and an administrator, gives
    `200` with a body byte-identical to the one for an unknown habit ID.
  - `listStreaks` for each of them never includes A's habit.
  - Extend `Tracking.Tests/Integration/EndpointEnumerationTests.cs` so both new operations
    require a session.
- [X] T023 [P] [US1] Write `Tracking.Tests/Integration/StreakStoreOutageTests.cs` (FR-022):
  - With the table missing, or `Streaks__ServiceUrl` pointing at a closed port, both operations
    return `503` `StreaksUnavailable` within `Streaks__TimeoutMs`, logged as `streak_read_failed`
    with `kind` (`data-model.md` §9).
  - Extend `Tracking.Tests/Integration/LogPrivacyTests.cs`: no streak value appears in any
    captured entry.
- [X] T024 [P] [US1] Write the library tests:
  - `frontend/ui-components/src/components/tp-streak/tp-streak.spec.tsx`: every row of the
    rendering table in [contracts/ui-components.md](contracts/ui-components.md), including
    singular "day", negative or non-integer inputs, and `role="status"` with `aria-live`.
  - Extend `tp-habit-card.spec.tsx`: the `streak` slot renders and collapses when empty.
  - Extend `frontend/ui-components/src/tokens/contrast.test.ts`: both `--tp-color-streak-*`
    tokens reach 4.5:1 against `--tp-color-surface`, in light and dark.
- [X] T025 [P] [US1] Write the app tests:
  - `frontend/web/src/tests/streaks.test.ts`:
    - `loadStreaks` reads every page into a map.
    - `watchStreak` resolves on the first changed reading, after `timeoutMs` with the last one,
      and at once on abort. It skips failed readings ([contracts/web-routes.md](contracts/web-routes.md)).
  - Extend `dashboard.test.ts`, `habits-list.test.ts` and `habit-detail.test.ts`:
    - Each card shows `tp-streak` from the map, with zeros for a missing habit.
    - A `503` marks only the streak area `unavailable`, while the habits and controls still
      render (FR-025).
    - After a log, the dashboard and the habit page call `watchStreak` for that habit
      (`data-model.md` §11 `AppStreakState`).
  - Extend `habit-api-client.test.ts` for `getStreak` and `listStreaks`.

### Implementation for User Story 1

- [X] T026 [P] [US1] Implement `computeStreak(days)` in `streak-processor/src/streak-rules.ts` per `data-model.md` §4 `StreakRules`: runs, `longestStreak`, `latestDoneDate`, and `currentStreak` with the later-missed-day rule. Use pure `YYYY-MM-DD` arithmetic with no time zone. Make T018 pass.
- [X] T027 [US1] Implement `streak-processor/src/streak-store.ts` (research R6):
  - Consistent reads of the habit's `DayStatus` items and its `Streak` item.
  - A builder for the `DayStatus` put: `data-model.md` §2 `DayStatus.pk`, `DayStatus.sk`,
    `DayStatus.status`, `DayStatus.changedAt` and `DayStatus.eventId`.
  - A builder for the `Streak` put: §1 `Streak.pk`, `Streak.sk`, `Streak.userId`,
    `Streak.teamId`, `Streak.habitId`, `Streak.currentStreak`, `Streak.longestStreak`,
    `Streak.latestDoneDate`, `Streak.version` and `Streak.updatedAt`.
  - The `Streak` put carries `version` + 1 and the condition `version = :read`, or
    `attribute_not_exists(pk)` for the first item.
- [X] T028 [US1] Implement `streak-processor/src/handler.ts` with `createConsumer` (depends on T012, T026, T027):
  - Accept `teampulse.tracking` / `ActivityLogged` / 1.
  - Apply the change to the day set, recompute, and return the two writes.
  - Return one `StreakUpdated` when §4's "changed" holds. Its `data` is `data-model.md` §5
    `IntegrationEvent` `StreakUpdated` (`userId`, `teamId`, `habitId`, `currentStreak`,
    `longestStreak`), taken from the new `Streak` item.
  - `outcome` is `applied`.
  - Make T020 pass.
- [X] T029 [P] [US1] Add `Tracking.Api/Domain/Streaks/StreakSnapshot.cs` and `Tracking.Api/Domain/Streaks/StreakDay.cs`:
  - `StreakSnapshot` holds `data-model.md` §1 `Streak.currentStreak`, `Streak.longestStreak` and
    `Streak.latestDoneDate`, with `CurrentOn(DateOnly today)` (§4, the read's current streak) and
    `Empty`.
  - `StreakDay.TryCreate(text, TimeProvider)` applies §8 `FieldRule.today`, reusing
    `LoggingWindow`'s one-day tolerance.
  - Make T019 pass.
- [X] T030 [P] [US1] Add the application layer for streak reads:
  - `Tracking.Api/Application/Abstractions/IStreakQueries.cs` (get one, list all for a user) and
    `StreakStoreUnavailableException.cs`.
  - `Tracking.Api/Application/Streaks/Models/StreakModel.cs`.
  - `Tracking.Api/Application/Streaks/Queries/`: `GetStreakQuery`, `GetStreakHandler`,
    `ListStreaksQuery` and `ListStreaksHandler`. The handlers validate `today` with
    `TrackingFieldRules`, map unavailability to `FailureKind.Unavailable`, apply `CurrentOn`, and
    page in memory ordered by `habitId`.
  - Add the `today` rule to `Tracking.Api/Application/Validation/TrackingFieldRules.cs` and
    `streak_read_failed` to `Tracking.Api/Application/TrackingLog.cs` (§9).
  - Register the handlers in `Tracking.Api/Application/ApplicationSetup.cs`.
- [X] T031 [US1] Add the infrastructure for streak reads (depends on T030):
  - `Tracking.Api/Infrastructure/Streaks/StreaksOptions.cs` and `StreaksOptionsValidator.cs` for
    `data-model.md` §10 `Streaks__TableName`, `Streaks__ServiceUrl` and `Streaks__TimeoutMs`.
  - `Tracking.Api/Infrastructure/Streaks/DynamoStreakQueries.cs`:
    - A `Query` on `data-model.md` §1 `Streak.pk` (`USER#<sub>`) with
      `begins_with(Streak.sk, "STREAK#")`, and a `GetItem` for one.
    - Map §1 `Streak.habitId`, `Streak.currentStreak`, `Streak.longestStreak` and
      `Streak.latestDoneDate` to `StreakSnapshot`.
    - A timeout, an unreachable host or `ResourceNotFoundException` →
      `StreakStoreUnavailableException`.
  - The `IAmazonDynamoDB` registration in `Tracking.Api/Infrastructure/InfrastructureSetup.cs`:
    `ServiceURL` with `BasicAWSCredentials("local", "local")` when `Streaks__ServiceUrl` is set,
    otherwise the default chain (research R9).
- [X] T032 [US1] Add `Tracking.Api/Api/Streaks/StreakEndpoints.cs` and `Tracking.Api/Api/Streaks/Contracts/StreakResponse.cs`, and map them from `Tracking.Api/Api/TrackingEndpoints.cs`:
  - `GET /habits/{habitId:guid}/streak` and `GET /streaks`, both requiring a session.
  - Results go through `ApiResults` and `FailureResults`.
  - The OpenAPI metadata matches `tracking.yaml` (operation IDs, `Today` parameter, `503`).
  - Remove the T017 override from `Tracking.Tests/ConformanceTests.cs`. Make T021–T023 pass.
- [X] T033 [P] [US1] Add the streak tokens and component in the library:
  - `--tp-color-streak-active` and `--tp-color-streak-muted`, light and dark, in
    `frontend/ui-components/src/tokens/tokens.css`.
  - `frontend/ui-components/src/components/tp-streak/tp-streak.tsx` and `tp-streak.css`, per
    [contracts/ui-components.md](contracts/ui-components.md).
  - The `streak` slot in `tp-habit-card.tsx` and `tp-habit-card.css`.
  - The previews in `src/index.html`, and the generated typings in `src/components.d.ts` and
    `src/svelte-elements.d.ts`.
  - Make T024 pass.
- [X] T034 [P] [US1] Add `trackingApi.getStreak` and `trackingApi.listStreaks` to `frontend/web/src/lib/api/client.ts`, with the generated `Streak` and `StreakPage` types.
- [X] T035 [US1] Implement `loadStreaks` and `watchStreak` in `frontend/web/src/lib/streaks.ts` per [contracts/web-routes.md](contracts/web-routes.md) (depends on T034).
- [X] T036 [US1] Show streaks on the dashboard in `frontend/web/src/routes/(app)/+page.svelte` (`data-model.md` §11 `AppStreakState`):
  - `streaks` and `streaksState` as runes, loaded in parallel with the habits and today's
    entries, and rendered in each card's `streak` slot.
  - After each successful log, `watchStreak` runs with one `AbortController` per habit, aborted
    on a new log and on leaving the page.
- [X] T037 [P] [US1] Show streaks in the habit list (`frontend/web/src/routes/(app)/habits/+page.svelte`, loaded once per visit, not per filter change) and on the habit page (`frontend/web/src/routes/(app)/habits/[habitId]/+page.svelte`, `getStreak`, with `watchStreak` after a log from that page). Make T025 pass.
- [X] T038 [P] [US1] Add `@teampulse/lambda-shared` and `@teampulse/streak-processor` to CI's Node job in `.github/workflows/ci.yml` if `npm test` doesn't already reach them. Make sure that job can start containers for the integration tests (the Testcontainers tests need Docker on the runner).
- [X] T039 [US1] Write the seeding helper and the first part of the `streaks` smoke check, and register `streaks` in `CHECK_NAMES` in `infra/local/smoke/src/registry.ts` (spec Assumptions, "Past days … are seeded on the bus"):
  - `infra/local/smoke/src/bus-seed.ts`: `seedActivityLogged({ userId, teamId, habitId,
    activityType, activityDate, status, previousStatus, occurredAt? })`.
    - It sends one `PutEvents` entry to the dispatcher: `teampulse.tracking` / `ActivityLogged`,
      with an envelope and `data` that match `envelope.schema.json` and
      `activity-logged.schema.json` exactly as Tracking publishes them (`data-model.md` §5
      `IntegrationEvent` `ActivityLogged`).
    - It gives each seed a fresh `eventId` and its own correlation ID, and returns both.
    - `userId` and `teamId` come from the member's token claims (`sub`, `team_id`).
  - `infra/local/smoke/src/checks/streaks.ts`:
    - Register a member and create a habit.
    - Seed today − 2 and today − 1 as done.
    - Log today as done through `PUT /api/tracking/habits/{id}/entries/{today}`, and wait up to
      10 s for `getStreak` to return 3 and 3.
    - Find a `StreakUpdated` in `/_local/events` under the `PUT`'s `X-Correlation-ID`, and validate
      it against its schema.
    - Change today to missed through the API. Expect 0 and 2.
    - On a second new habit, log today and then yesterday through the API (the window allows the
      day before creation). Expect 1, then 2 (SC-008's walkthrough path).
- [X] T040 [US1] Register `streak-processor` in `dispatcher/src/functions.ts` (`import('@teampulse/streak-processor')`). Then bring up the stack and run `smoke streaks`. The dispatcher starts with the shipped routing rule, and the US1 independent test passes in the app (quickstart sections 1 and 2).

**Checkpoint**: User Story 1 works end to end. A member sees their streak grow within seconds of
logging, and nobody else can read it.

---

## Phase 4: User Story 2 - Corrections and late logging keep the streak right (Priority: P1)

**Goal**: whatever order changes arrive in, and however often each is delivered, the streak always
matches the entries as they stand. A `StreakUpdated` is published exactly once per real change.

**Independent Test**: log a gap day late and the run joins up. Change a done day inside a run to
missed and both values are recomputed. Then deliver the same events again, shuffled and repeated:
the final streaks are identical, and no extra `StreakUpdated` is published.

### Tests for User Story 2

- [X] T041 [P] [US2] Write `streak-processor/test/ordering.property.test.ts` (SC-002):
  - Generate random entry histories, with changes of the same day and status flips, over up to
    30 days, from a seeded pseudo-random generator so failures reproduce.
  - Feed each history through the handler, against DynamoDB Local, in at least 100 shuffled
    orders with random repeats.
  - Assert that the final `Streak` item equals `computeStreak` over the final statuses, which
    are chosen by `data-model.md` §2's replacement rule on `DayStatus.changedAt` and
    `DayStatus.eventId`.
- [X] T042 [P] [US2] Write `streak-processor/test/corrections.integration.test.ts`:
  - **US2-1:** a late-filled gap joins the run.
  - **US2-2:** a done day inside a run changed to missed splits it, and `longestStreak` drops.
  - **US2-3:** missed → done → missed processed in every order ends at the final status.
  - **US2-5:** a stale change gives outcome `stale`, no `Streak` write and no `StreakUpdated`.
    So does a change that leaves both values unchanged.
  - **US2-6:** a change that alters a value publishes exactly one `StreakUpdated`.
  - **Equal `occurredAt`:** the greater `eventId` wins.
- [X] T043 [P] [US2] Write `streak-processor/test/redelivery.integration.test.ts`:
  - **SC-003:** deliver every event of a run a second time. Expect zero changed items and zero
    additional `StreakUpdated`.
  - **US2-7:** make the fake bus fail `PutEvents` once. The handler rejects, and the next delivery
    publishes the stored `StreakUpdated` with the same `eventId`, with the `Streak` item
    unchanged (`data-model.md` §3 `ProcessedEvent.sentAt`).
  - **Concurrency:** twenty deliveries for one habit on different days, run concurrently. The
    final streak is correct and `consumer_conflict_retry` was logged.
  - **Expiry:** every `ProcessedEvent` item has an `expiresAt` 7 days after `processedAt`.

### Implementation for User Story 2

- [X] T044 [US2] Implement the replacement rule in `streak-processor/src/handler.ts` and `streak-store.ts`:
  - An incoming change replaces the stored `DayStatus` only by `data-model.md` §2's rule.
  - Otherwise it returns no writes and `outcome: 'stale'`.
  - Make T042 pass.
- [X] T045 [US2] Make the processor's concurrency and change detection hold under T041 and T043:
  - The `Streak` put's `version` condition must make a concurrent stale write cancel the
    transaction, so T012's re-run recomputes from fresh reads.
  - "Changed" compares against the values read in the same attempt.
  - Fix whatever T041 or T043 exposes. Record any rule clarification in
    `backend/services/tracking/streak-rules/README.md`, and add the case to `cases.json`.
- [X] T046 [US2] Extend the `streaks` smoke check in `infra/local/smoke/src/checks/streaks.ts` (quickstart section 3), on a third habit, with T039's `bus-seed.ts`:
  - Seed today − 3 and today − 1 as done. Expect 1 and 1.
  - Seed today − 2 as done (a late fill). Expect 3 and 3.
  - Seed today − 2 as missed with a later `occurredAt`. Expect 1 and 1.
  - Seed the earlier done change for today − 2 again, with its original `eventId`. Nothing
    changes.
  - Expect exactly one `StreakUpdated` per value change, under each seed's correlation ID.

**Checkpoint**: User Stories 1 and 2 both work. Corrections, late logging, repeats and any
delivery order end at the streak the entries describe.

---

## Phase 5: User Story 3 - Events reach their consumers reliably (Priority: P1)

**Goal**: failed deliveries are retried with growing delays and then parked, with the reason, in
the consumer's dead-letter queue, where the operator can list them. A failing event never blocks
the others.

**Independent Test**: an `ActivityLogged` reaches the processor and its `StreakUpdated` reaches the
bus. An event the processor can't handle is parked in the dead-letter queue with its reason, and a
valid event sent afterwards is still processed.

### Tests for User Story 3

- [X] T047 [P] [US3] Write `dispatcher/test/retries.test.ts` with an injected clock and a fake SQS client (`data-model.md` §7 `Delivery`):
  - **A handler failing twice, then succeeding:** delivered on attempt 3, after
    `DELIVERY_RETRY_BASE_DELAY_MS × 2^(attempt−1)` delays. `event_retry_scheduled` is logged each
    time, and nothing is dead-lettered.
  - **A handler failing every attempt, and a timeout:** one `SendMessage` to
    `<FUNCTION>_DEAD_LETTER_QUEUE_URL`. The body is the original event, and the attributes are
    §7 `DeadLetter.RequestID`, `DeadLetter.ErrorCode` (`"200"` or `"Timeout"`) and
    `DeadLetter.ErrorMessage` (at most 1,024 characters). `event_dead_lettered` is logged.
  - **`DELIVERY_RETRY_ATTEMPTS=0`:** dead-letters after one attempt.
  - **Independence:** another event delivered while one is waiting to retry is processed at once
    (US3-5).
  - **The real handler, end to end (US3 Independent Test):** register the real
    `@teampulse/streak-processor` handler, with `AWS_ENDPOINT_URL_DYNAMODB` pointing at a closed
    local port and `DELIVERY_RETRY_BASE_DELAY_MS=100`. A valid `ActivityLogged` is attempted
    three times and then dead-lettered with `ErrorCode` `"200"`. A schema-invalid one is
    dead-lettered by the handler itself with `InvalidEvent`, after a single attempt.
- [X] T048 [P] [US3] Write `dispatcher/test/dead-letters.test.ts` for `GET /_local/dead-letters` ([contracts/dispatcher-delivery.md](contracts/dispatcher-delivery.md)):
  - **Peeking:** with `VisibilityTimeout: 0`, repeated until no new `MessageId` appears, and
    deduplicated.
  - **Fields:** every field of the response example, with `null` `eventId` and `correlationId`
    when the event lacks them, oldest first, capped by `limit`.
  - **Errors:** `400` for a missing or unknown `function` or a bad `limit`, `503` when the SQS
    client fails.
  - **Read-only:** no `DeleteMessage` is ever sent.
- [X] T049 [P] [US3] Extend `streak-processor/test/handler.integration.test.ts` (FR-004, the spec's edge case "Malformed or unknown event"):
  - An `ActivityLogged` with invalid `data`, and one with `schemaVersion` 2, reach no `process`.
    Each produces one `InvalidEvent` dead letter, and the handler resolves, so nothing is retried.
  - A table that doesn't exist makes the handler reject, so the platform retries.

### Implementation for User Story 3

- [X] T050 [US3] Add retries and dead-lettering to `dispatcher/src/delivery.ts` (research R3):
  - Schedule retries per `data-model.md` §7 `Delivery.attempt` and `Delivery.nextAttemptAt` with
    timers that block nothing.
  - After the last attempt, send the dead-letter message with the dispatcher's SQS client. The
    body is the original event, and the attributes are §7 `DeadLetter.RequestID`,
    `DeadLetter.ErrorCode` (`"200"` or `"Timeout"`) and `DeadLetter.ErrorMessage`.
  - Log the §9 `LogEvent` entries `event_retry_scheduled`, `event_dead_lettered` and
    `dead_letter_send_failed`.
  - Make T047 pass.
- [X] T051 [US3] Implement `GET /_local/dead-letters` in `dispatcher/src/dead-letters.ts` and route it in `dispatcher/src/server.ts`. Make T048 pass.
- [X] T052 [US3] Make T049 pass in `streak-processor/src/handler.ts` and `shared/src/consumer.ts`: invalid events go through T011's dead-letter path, and store errors propagate as rejections.
- [X] T053 [US3] Extend the `streaks` smoke check in `infra/local/smoke/src/checks/streaks.ts` (SC-005, quickstart section 5):
  - Send an `ActivityLogged` with invalid `data` and a unique correlation ID straight to the
    dispatcher's `PutEvents`.
  - Poll `/_local/dead-letters?function=streak-processor` for up to 2 minutes until it appears,
    with `errorCode` `InvalidEvent` and a reason.
  - Log another day in the app API and check that the streak still updates.
- [X] T054 [US3] Check the restart behaviour by hand (US3-6), and record the result in research.md R17:
  - Restart `event-dispatcher` and confirm the routing is the same.
  - Re-send an already processed `ActivityLogged` through `PutEvents` and confirm outcome
    `duplicate` and no new `StreakUpdated`.

**Checkpoint**: User Stories 1 to 3 work. Deliveries are independent, retried, and parked with
their reason when they keep failing.

---

## Phase 6: User Story 4 - Follow one event through the pipeline (Priority: P2)

**Goal**: one correlation ID and one trace lead from the member's click through `ActivityLogged`,
the delivery, the processor's run and `StreakUpdated`, with no wellness detail anywhere.

**Independent Test**: log a day, take the correlation ID from the response, and find the request,
the delivery, the processor's run and `StreakUpdated` under it in Loki and in one Jaeger trace.

### Tests for User Story 4

- [X] T055 [P] [US4] Extend `shared/test/consumer.test.ts` with an in-memory OpenTelemetry tracer provider registered for the test:
  - The `process <detail-type>` span's parent is the incoming `traceparent`.
  - The outgoing envelope's `traceparent` is that span's.
  - Every log entry carries the span's `traceId`.
  - Without a provider, the outgoing `traceparent` equals the incoming one (FR-010).
- [X] T056 [P] [US4] Write `dispatcher/test/telemetry.test.ts` with in-memory span and log exporters:
  - A delivery creates a `deliver <detail-type>` span whose parent is the envelope's
    `traceparent`.
  - A hosted function's log entries are exported with `service.name` equal to the function name.
  - Nothing is exported when `OTEL_EXPORTER_OTLP_ENDPOINT` is unset.

### Implementation for User Story 4

- [X] T057 [US4] Add spans to `shared/src/tracing.ts` and `shared/src/consumer.ts`:
  - The consumer span, with the incoming context as parent.
  - Messaging attributes from `@opentelemetry/semantic-conventions`: IDs and the detail type only.
  - The outgoing `traceparent` from it.
  - Make T055 pass.
- [X] T058 [US4] Implement `dispatcher/src/telemetry.ts` and call it from `dispatcher/src/server.ts` before anything else (research R11):
  - A tracer provider (`sdk-trace` with `context-async-hooks`) and the OTLP HTTP trace exporter.
  - One logger provider per hosted function, plus one for the dispatcher, with the OTLP HTTP log
    exporter.
  - Route the dispatcher's `log.ts` and the shared module's `setLogSink` to them, still writing
    stdout.
  - The `deliver` span in `delivery.ts`.
  - Flush on `SIGTERM`.
  - Make T056 pass.
- [X] T059 [US4] Extend the `streaks` smoke check in `infra/local/smoke/src/checks/streaks.ts` (US4-1, US4-3, SC-007), using `infra/local/smoke/src/loki.ts`:
  - **Under the last log's correlation ID, Loki has:** `activity_logged` (tracking),
    `event_delivered` (dispatcher) and `event_processed` with outcome `applied`
    (streak-processor).
  - **Under the dead-lettered event's correlation ID:** `event_rejected`.
  - **Privacy:** no entry from tracking, the dispatcher or the processor contains the habit name
    or the session token. Neither does the `/_local/dead-letters` listing (SC-007).
- [X] T060 [US4] Verify the single trace in Jaeger by hand (quickstart section 6). It should hold the `PUT` request, the outbox publish, `deliver ActivityLogged`, `process ActivityLogged` and the `StreakUpdated` publish. Record what you see, and any span name differences, in research.md R17.

**Checkpoint**: all four user stories work, and any streak can be traced from click to consumer.

---

## Phase 7: Polish & cross-cutting concerns

**Purpose**: load, documentation and the final checks that span every story.

- [X] T061 [P] Write the named-only `streaks-load` smoke check in `infra/local/smoke/src/checks/streaks-load.ts`, and add it to `NAMED_ONLY_CHECK_NAMES` in `infra/local/smoke/src/registry.ts` (SC-004):
  - Have 10 members (`STREAKS_LOAD_MEMBERS`, the local figure of SC-004) log today as done at once, through the API.
  - For each `ActivityLogged`, find its `StreakUpdated` under the same correlation ID within 10 s
    of the `ActivityLogged`'s `receivedAt`.
  - SC-001: each member polls `getStreak` every 1 s, as the app does from the moment its `PUT` returns. Record
    the time until it shows 1. Require a 95th percentile of at most 5 s, and print it.
- [X] T062 [P] Update `README.md`:
  - A streaks section: what counts, current and longest, the lapse rule, and refresh after
    logging.
  - The event pipeline: routing, retries, dead letters and the consumer outbox (D21, D22).
  - How to list the dead-letter queue (the `/_local/dead-letters` command).
  - The local limitations: pending retries and ElasticMQ messages don't survive restarts.
  - The new smoke checks.
  - The walkthrough steps (SC-008): mark today as done and see the streak appear, then log
    yesterday with a copy-paste `curl` command and see it grow to 2. Explain why the app doesn't
    offer yesterday for a habit created today.
- [X] T063 [P] Update `CLAUDE.md`:
  - Repository status: slice 5 is built.
  - The new pins (research R1).
  - The Lambda workspaces and their test commands (`npm test -w @teampulse/streak-processor`,
    `npm test -w @teampulse/lambda-shared`).
  - The `streaks` and `streaks-load` smoke checks, and the `/_local/dead-letters` command.
  - `npm test` now also needs Docker, for the streak processor's Testcontainers tests. Document
    `DOCKER_HOST` for it, as for `dotnet test`.
  - Widen the "Data access is EF Core only" rule: it applies to the relational databases, and
    DynamoDB is read through the AWS SDK behind an application port.
- [X] T064 [P] Re-read `docs/architecture/system-design.md` D21, D22 and sections 4.3, 7, 9.1 and 9.2 against what was built. Fix any drift there, or in [contracts/](contracts/), before finishing.
- [X] T065 Run every check and record the results in research.md R17 (SC-002, SC-003, SC-006, SC-007):
  - `dotnet build` and `dotnet test` from `backend/`.
  - `npm run build`, `npm run lint` and `npm test` from the root.
  - `docker compose up -d --build --wait`, then `docker compose run --rm smoke`, `smoke streaks`
    and `smoke streaks-load`.
- [X] T066 Run [quickstart.md](quickstart.md) end to end on a fresh installation (`docker compose down -v` first), including the timed walkthrough (SC-008, under 5 minutes). Fix anything that doesn't match, in the code or in quickstart.md.

---

## Dependencies & execution order

### Phase dependencies

- **Setup (Phase 1):** no dependencies. T005 needs T003 and T004.
- **Foundational (Phase 2):** needs Setup, and blocks every story. T012 needs T009–T011. T014
  needs T013.
- **US1 (Phase 3):** needs Foundational. The rest of the stack needs T040's registration before
  the dispatcher accepts the shipped routing rule.
- **US2 (Phase 4):** needs US1's processor (T026–T028), because it hardens the same handler. It
  doesn't need US1's reads or UI.
- **US3 (Phase 5):** needs Foundational and T028, the handler that the invalid-event tests drive.
  It is independent of US2.
- **US4 (Phase 6):** needs Foundational. Its smoke step (T059) builds on T039.
- **Polish (Phase 7):** needs every story to be complete.

### User story dependencies

- **US1 (P1):** the MVP. It needs only Foundational.
- **US2 (P1) and US3 (P1):** both build on US1's processor. They don't depend on each other.
- **US4 (P2):** independent of US2 and US3. It adds telemetry around the same flow.

### Within each story

- Tests first, and confirmed failing.
- Rules and domain types, then stores and handlers, then endpoints, then the UI, then the smoke
  steps.
- The `streaks.ts` smoke file is extended in order: T039 → T046 → T053 → T059.

### Parallel opportunities

- **Setup:** T002, T003 and T004 together.
- **Foundational tests:** T006, T007 and T008 together. **Implementation:** T009, T010, T011,
  T013, T015, T016 and T017 together.
- **US1 tests:** T018–T025 together. **US1 implementation:** the processor track (T026 → T027 →
  T028), the Tracking track (T029, T030 → T031 → T032) and the UI track (T033, T034 → T035 →
  T036, T037) proceed in parallel.
- **US2 and US3** can run in parallel once T028 is done, apart from the shared smoke file.
- **Polish:** T061–T064 together.

---

## Parallel example: User Story 1

```bash
# All US1 tests at once:
Task: "T018 streak-rules.test.ts against cases.json"
Task: "T019 StreakSnapshotCasesTests + StreakDayTests"
Task: "T020 handler.integration.test.ts on DynamoDB Local"
Task: "T021 StreakReadTests"  ;  Task: "T022 StreakPrivacyTests"  ;  Task: "T023 StreakStoreOutageTests"
Task: "T024 tp-streak spec + card slot + contrast"  ;  Task: "T025 streaks/dashboard/list/detail app tests"

# Then three implementation tracks side by side:
Task: "T026 streak-rules.ts" → "T027 streak-store.ts" → "T028 handler.ts"
Task: "T029 Domain/Streaks" + "T030 Application/Streaks" → "T031 Infrastructure/Streaks" → "T032 Api/Streaks"
Task: "T033 tp-streak + tokens" + "T034 client.ts" → "T035 streaks.ts" → "T036 dashboard" + "T037 list and detail"
```

---

## Implementation strategy

### MVP first (User Story 1 only)

1. Phase 1 (Setup) and Phase 2 (Foundational).
2. Phase 3 (US1), finishing with T040: the stack starts with the routing rule and the streak
   appears in the app.
3. **Stop and validate:** quickstart sections 1, 2 and 4, plus `smoke streaks`.

### Incremental delivery

1. Foundation → US1 (streaks visible: the MVP).
2. + US2: corrections, ordering and repeats are proven correct.
3. + US3: retries, dead letters and listing.
4. + US4: one trace from click to consumer.
5. Polish: load check, docs and the full quickstart.

Each step leaves `dotnet test`, `npm test` and `smoke all` green.

---

## Notes

- [P] tasks touch different files and depend on no unfinished task.
- Commit only when the user asks (CLAUDE.md).
- Record any finding that changes a design decision in research.md R17. If it contradicts the
  system design, update its decision log first.
