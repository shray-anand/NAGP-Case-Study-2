---

description: "Task list for the Notifications and Reminders slice"
---

# Tasks: Notifications and Reminders

**Input**: design documents in `specs/007-notifications-reminders/`: [plan.md](plan.md),
[spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/) and [quickstart.md](quickstart.md). The canonical contracts were written
in the plan phase:
- [`contracts/events/reminder-due.schema.json`](../../contracts/events/reminder-due.schema.json)
- [`contracts/events/schedules.json`](../../contracts/events/schedules.json) and
  [`schedules.schema.json`](../../contracts/events/schedules.schema.json)
- [`contracts/notifications/notification-entry.schema.json`](../../contracts/notifications/notification-entry.schema.json)
- [`contracts/events/routing.json`](../../contracts/events/routing.json) gains its eight rules story
  by story, each with the handlers that consume them (T034, T043, T049), so the stack never routes
  an event to the worker before it can handle it (research R11)

**AWS resources come in slice 9** (plan, Constitution Check VI): the queue and its dead-letter queue
with the queue policy, the `reminder-due-daily` scheduled rule with its input transformer (research
R10), the `/teampulse/notifications` log group with read access for the operator role only (spec
FR-023), the table, and the task role of system design 9.2. This slice builds only what they need:
the `cloudwatch` sink (T017) and the contracts they are built from.

**Tests**: included, because the spec requires them (FR-029 to FR-032, SC-003 to SC-006) and the
constitution's quality gates need unit tests for the rules, plus contract and authorization tests.
Within each phase, write the test tasks first and confirm they fail until the implementation lands.

**Entry shapes**: every notification entry a .NET test records is checked against
`notification-entry.schema.json` by the recording sink itself (T018), with the checker
`ContractSchema.LoadJsonSchema` (T013), and every entry the smoke checks read from Loki is checked
against it with `smoke/event-schema.ts`.

**Organization**: tasks are grouped by user story (US1–US4 in spec.md). Pin .NET packages only in
`Directory.Packages.props` (research R1). No new Node packages.

**Field rules**: `data-model.md` is the canonical source for every item attribute, rule, entry
field, message, log event and setting. Tasks cite it as `data-model.md` §N `Entity.field` instead of
repeating the constraints.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US4 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **Worker:** `backend/services/notification/TeamPulse.Notification.Worker/`, called `Worker/`
  below. Root namespace `TeamPulse.Notification`
- **Worker tests:** `backend/services/notification/TeamPulse.Notification.Tests/`, called
  `Notification.Tests/` below
- **DynamoDB library:** `backend/building-blocks/TeamPulse.BuildingBlocks.DynamoDb/`, called
  `BuildingBlocks.DynamoDb/` below
- **Test plumbing:** `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/` and
  `TeamPulse.BuildingBlocks.Tests/`, called `BuildingBlocks.Testing/` and `BuildingBlocks.Tests/`
- **Dispatcher:** `infra/local/event-dispatcher/`, called `dispatcher/` below
- **Smoke checks:** `infra/local/smoke/src/`, called `smoke/` below

Run `dotnet` commands from `backend/` and npm commands from the repository root. On this machine
Docker runs inside WSL: run `docker …` as
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" -- docker …`
(this worktree's path when testing this branch). The .NET integration tests need Docker
(`DOCKER_HOST=tcp://localhost:2375`, CLAUDE.md).

Every C# file follows the CLAUDE.md conventions: XML documentation, regions in the fixed order,
one top-level type per file, explicit constructors with `private readonly` fields. The worker uses
the event-handler layout of research R2, not the D16 domain-model layout. Node code uses erasable
TypeScript only (no enums, explicit `.ts` import extensions).

**Slice 7 runs in parallel** on `006-insights-manager-view`. Don't edit
`dispatcher/src/functions.ts` or `dispatcher/src/delivery.ts`, and keep edits to shared files
(`server.ts`, `compose.yaml`, `routing.json`, the system design) to added lines where possible
(FR-026, research R12).

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: the new pins and references, and the local resources the worker and the dispatcher
need (research R1, R16).

- [X] T001 Pin and reference the new packages (research R1):
  - In `backend/Directory.Packages.props`, add `AWSSDK.SQS` `4.0.100.26`, `AWSSDK.CloudWatchLogs`
    `4.0.108.2` and `Testcontainers` `4.16.0`, each with a comment naming this slice's research R1.
  - `Worker/TeamPulse.Notification.Worker.csproj`: reference
    `TeamPulse.BuildingBlocks.DynamoDb`, `AWSSDK.SQS` and `AWSSDK.CloudWatchLogs`.
  - `BuildingBlocks.Testing/TeamPulse.BuildingBlocks.Testing.csproj`: reference `Testcontainers`
    and `AWSSDK.SQS`, and `TeamPulse.BuildingBlocks.DynamoDb` if the fixtures need it.
  - `Notification.Tests/TeamPulse.Notification.Tests.csproj`: check that it reaches
    `TeamPulse.BuildingBlocks.Testing` and the OpenTelemetry in-memory exporter
    (`OpenTelemetry.Exporter.InMemory`), as other test projects do.
  - `backend/services/notification/Dockerfile`: copy and restore
    `TeamPulse.BuildingBlocks.DynamoDb` as the Challenge Dockerfile does.
  - Confirm with `dotnet build` that `AWSSDK.Core` still resolves to 4.0.103 only.
- [X] T002 [P] Declare the local stand-ins (research R16):
  - `infra/local/elasticmq/elasticmq.conf`: queues `notification` and `notification-dlq` with the
    settings in `data-model.md` §10 (visibility 60 s, receive wait 20 s, `deadLettersQueue` after 5
    receives).
  - `infra/local/dynamodb/tables.json`: `notification-reminders` (`pk`, `sk`, TTL `expiresAt`), and
    the `$comment` pointing at this slice's data model sections 1 to 5.
  - `infra/local/loki/config.yaml`: `limits_config.otlp_config.resource_attributes.attributes_config`
    with `action: index_label` for `teampulse.log_stream` (research R9).
- [X] T003 [P] Settings in `compose.yaml` and `.env.example` (`data-model.md` §14):
  - `notification`: `AWS_REGION`, `Queue__Url`, `Queue__DeadLetterUrl`, `Queue__ServiceUrl`,
    `Reminders__ServiceUrl`, `Reminders__TimeoutMs: 5000`, `NotificationLog__Target: otlp`, with
    comments naming research R3, R9 and R16. No `depends_on` on the stand-ins.
  - `event-dispatcher`: `NOTIFICATION_QUEUE_URL`, `NOTIFICATION_DEAD_LETTER_QUEUE_URL`,
    `SCHEDULES_ENABLED: ${SCHEDULES_ENABLED:-true}` and
    `SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION: ${SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION:-}`.
  - `smoke`: `NOTIFICATIONS_LOAD_MEMBERS` (default 50) and `NOTIFICATIONS_LOAD_ACTIVE` (default 10).
  - `.env.example`: the schedule override and the two load settings, with one-line explanations.
- [X] T004 [P] Move the `dispatcher` smoke check's sample to an unrouted type (research R11): in
  `smoke/checks/dispatcher.ts`, send source `teampulse.smoke` and detail-type `SmokeProbe` instead
  of `HabitCreated` and `HabitArchived`, and update its comment. Its assertions are unchanged.

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: everything every story needs: DynamoDB writes, the ElasticMQ fixture, the message
readers, the queue consumer with dead-lettering and retries, the claim protocol and both sinks, and
the dispatcher's queue forwarding. No routing rule targets the queue yet.

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [X] T005 [P] `DynamoStore.WriteAsync` and the classification change (research R13) in
  `BuildingBlocks.Tests/DynamoDb/DynamoStoreWriteTests.cs` and the existing classification tests:
  a write past `TimeoutMs` becomes `DynamoStoreUnavailableException` (`timeout`); an unreachable
  endpoint becomes `unreachable`; `ConditionalCheckFailedException` and
  `TransactionCanceledException` reach the caller unchanged; reads behave as before.
- [X] T006 [P] JSON Schema checks outside `contracts/events/` in
  `BuildingBlocks.Tests/Testing/JsonSchemaTests.cs`:
  - `ContractSchema.LoadJsonSchema("contracts", "notifications", "notification-entry.schema.json")`
    loads the file and resolves its `#/$defs/...` references.
  - A valid entry of each kind passes.
  - Each of these fails, with a difference naming the path and never the value: a wrong `const`; a
    number below `minimum` or above `maximum`; an array below `minItems`; a string above
    `maxLength`; a value matching no `oneOf` branch, or two; an undeclared property.
  - A schema using a validation keyword the checker doesn't enforce fails to load, naming the
    keyword. Annotations (`title`, `description`, `$comment`, `x-*`) are fine.
  - The existing `ContractSchemaTests` and `EventSchemaTests` still pass, so `EventAssertions` keeps
    working for every event schema.
- [X] T007 [P] Reader contract tests (research R4) in
  `Notification.Tests/Unit/EventReaderContractTests.cs`: for `envelope.schema.json` and each of
  the nine consumed schemas (`data-model.md` §9), read the real file under `contracts/events/`
  with `RepositoryPaths`, build a valid sample from it and assert the reader accepts it, then
  derive invalid samples (each required property removed, an unknown property added, each enum,
  pattern, format, minimum and maximum violated) and assert each is rejected with a message that
  names the path and never the value. Also the EventBridge shape (missing `source`, `detail-type`,
  non-object `detail`) and unaccepted triples (unknown detail type, schema version 2).
- [X] T008 [P] Unit tests in `Notification.Tests/Unit/`:
  - `NotificationIdsTests.cs`: each identity's format per `data-model.md` §8
    `NotificationEntry.notificationId`.
  - `EntryContractTests.cs`: an entry of each kind built by `NotificationEntry`'s factory methods
    validates against `notification-entry.schema.json` loaded with `ContractSchema.LoadJsonSchema`
    (T013), carries `traceId` only when the cause had a `traceparent`, and has no member beyond
    the schema's.
  - `RetryBackoffTests.cs`: `min(2 × 2^(receiveCount−1), 60)` seconds (research R3).
  - `OptionsValidatorTests.cs`: every rule for the `Queue__*` and `NotificationLog__*` settings in
    `data-model.md` §14, with messages naming the setting, never its value.
- [X] T009 [P] Queue consumer tests (research R3) in
  `Notification.Tests/Integration/QueueConsumerTests.cs`, with the ElasticMQ fixture (T012) and a
  test handler registered for one triple:
  - a processed message is deleted and logs `event_processed`;
  - a never-retry message goes to the dead-letter queue with `ErrorCode: InvalidEvent`, a
    `RequestID` and the body unchanged (`data-model.md` §10 dead-lettered message), within one
    receive, and is deleted from the queue; other messages keep flowing;
  - a handler that throws a retryable failure leaves the message, sets its visibility per T008's
    backoff, and after the 5th receive the redrive moves it to `notification-dlq` with no
    `ErrorCode`;
  - a handler running longer than the visibility timeout is not received a second time (heartbeat);
  - at most `Queue__MaxConcurrency` handlers run at once;
  - stopping the host lets in-flight handlers finish and doesn't delete unfinished messages.
- [X] T010 [P] Claim protocol tests (research R7) in
  `Notification.Tests/Integration/DeliveryClaimTests.cs`, against DynamoDB Local with the
  recording sink:
  - a first claim writes one entry and ends `delivered`; a second delivery of the same identity
    writes nothing (outcome `duplicate`);
  - 10 concurrent copies of one identity write exactly one entry;
  - a live `pending` claim makes another copy fail retryably; after the lease it succeeds;
  - a crash simulated between writing and confirming (sink succeeds, confirm skipped) leaves
    `pending`; after the lease, a redelivery writes a second identical entry and confirms (the
    accepted duplicate), and nothing is lost;
  - a sink failure releases the claim, so the retry delivers;
  - reminder claims get `expiresAt`; other kinds don't.
- [X] T011 [P] Sink tests (research R9) in `Notification.Tests/Integration/SinkTests.cs`:
  - the OTLP sink, with the in-memory exporter, emits one record per entry with the resource
    `service.name=notification` and `teampulse.log_stream=notifications`, the entry JSON as body,
    and the attributes `notificationId`, `kind`, `userId`, `correlationId`; the host's logger
    provider never receives it; a failed flush is a sink failure;
  - the CloudWatch sink, with a fake `IAmazonCloudWatchLogs`, creates its stream once and sends the
    entry JSON as the message to `NotificationLog__LogGroupName`; a service error is a sink failure.

### Implementation for the foundation

- [X] T012 [P] `ElasticMqContainerFixture` in `BuildingBlocks.Testing/ElasticMqContainerFixture.cs`:
  a generic Testcontainers container `softwaremill/elasticmq-native:1.7.1` with a configuration
  file declaring a test queue and its dead-letter queue (5 receives), one per test assembly like
  `DynamoDbContainerFixture`, exposing the queue URLs and an `IAmazonSQS` with placeholder keys.
- [X] T013 [P] `ContractSchema.LoadJsonSchema(params string[] path)` in
  `BuildingBlocks.Testing/ContractSchema.cs` (and `EventSchema.cs` where the checks live), with full
  XML documentation:
  - Load any JSON Schema file under the repository through the same OpenAPI 3.1 wrapper as
    `LoadEventSchema`, rewriting `#/$defs/<name>` references to the wrapper's components.
  - Enforce `const`, `minimum`, `maximum`, `minItems` and `maxLength` in the shared checker, so
    event schemas get them too. If an existing test then fails, fix the event or its schema, not
    the check.
  - Refuse to load a schema with a validation keyword the checker doesn't enforce.
  - `LoadEventSchema` keeps its signature and behaviour otherwise.
  - Makes T006 pass.
- [X] T014 [P] `DynamoStore<TMarker>.WriteAsync` and the classification change in
  `BuildingBlocks.DynamoDb/DynamoStore.cs` and `DynamoStoreFailure.cs` (research R13), with full
  XML documentation. Makes T005 pass.
- [X] T015 [P] Message readers in `Worker/Events/` (research R4): `EventEnvelopeReader`,
  `ReadResult`, `EventCatalog` (the nine accepted triples), and one strict reader per event whose
  members mirror its schema exactly: `HabitCreatedData`, `HabitClosedData` (for `HabitArchived` and
  `HabitCompleted`), `ActivityLoggedData`, `StreakUpdatedData`, `BadgeAwardedData`,
  `ChallengeJoinedData`, `ChallengeProgressUpdatedData` and `ReminderDueData`. Problems name the
  path and the check, never a value. Makes T007 pass.
- [X] T016 Messaging in `Worker/Messaging/` (research R3), after T015:
  - `QueueOptions` with `QueueOptionsValidator` (`data-model.md` §14 `Queue__*`), and
    `QueueClientFactory` (placeholder keys when `Queue__ServiceUrl` is set, otherwise the default
    chain, as `DynamoStoreClient` does).
  - `IEventHandler` (one per accepted triple, returning a `ProcessingOutcome`:
    `applied`, `unchanged`, `duplicate`, `stale`), `MessageDispatcher` (read, then route by
    `source` and `detail-type`), `RetryableFailure` (with its `errorKind` from `data-model.md` §13).
  - `QueueConsumer` (a `BackgroundService`): long polling, bounded concurrency, delete on success,
    `DeadLetterSender` for never-retry failures (`data-model.md` §10), `RetryBackoff` for retryable
    ones, `VisibilityHeartbeat` while a handler runs.
  - Makes T008's backoff and validator tests pass; T009 passes once T018 and T019 host it.
- [X] T017 Delivery in `Worker/Delivery/` and `Worker/Store/` (research R7, R9), after T014:
  - `NotificationKind`, `NotificationIds` and `NotificationEntry` with one factory method per kind.
    Each sets the fields of `data-model.md` §8: `NotificationEntry.schemaVersion`,
    `NotificationEntry.notificationId`, `NotificationEntry.kind`, `NotificationEntry.userId`,
    `NotificationEntry.about`, `NotificationEntry.details` (exactly that kind's fields),
    `NotificationEntry.eventId`, `NotificationEntry.correlationId` and `NotificationEntry.traceId`
    from the causing envelope; the sink sets `NotificationEntry.deliveredAt` when it writes.
  - `NotificationStoreMarker`, registered with
    `AddTeamPulseDynamoStore<NotificationStoreMarker>("Reminders", "notification-reminders")`.
  - `Store/DeliveryClaims`: the claim, confirm and release operations of `data-model.md` §4,
    setting `DeliveryClaim.state`, `DeliveryClaim.claimToken`, `DeliveryClaim.leaseUntil`,
    `DeliveryClaim.claimedAt`, `DeliveryClaim.deliveredAt` and, for reminders only,
    `DeliveryClaim.expiresAt`, and reading the old item on condition failure.
  - `NotificationDeliverer`: claim → sink → confirm, with release on sink failure, logging
    `notification_delivered` and `delivery_claim_lost` (`data-model.md` §13).
  - `INotificationSink`, `OtlpNotificationSink` (its own `LoggerProvider` and resource, `ForceFlush`
    with `NotificationLog__FlushTimeoutMs`), `CloudWatchNotificationSink` (stream created at start,
    `PutLogEvents`), and `NotificationLogOptions` with its validator.
  - Makes T008's identity and entry tests and T011 pass.
- [X] T018 Test host in `Notification.Tests/Integration/NotificationWorkerFactory.cs`, after T012,
  T013 and T017: the worker hosted with `TeamPulseFactory<Program>` against the DynamoDB Local and
  ElasticMQ fixtures, `NotificationLog__Target` replaced by a `RecordingNotificationSink`
  (implementing `INotificationSink`) that keeps every entry and checks it against
  `notification-entry.schema.json` with `ContractSchema.LoadJsonSchema`, a capturing logger, and
  helpers to send an EventBridge-shaped message for any event and to wait until the queue is
  drained.
- [X] T019 Host wiring and logs, after T016, T017 and T018:
  - `Worker/NotificationLog.cs`: `LoggerMessage` methods for every worker event in
    `data-model.md` §13, with the listed fields only.
  - `Worker/NotificationTelemetry.cs`: an `ActivitySource` for one consumer span per message,
    continuing the envelope's `traceparent`, added to the tracer provider.
  - `Worker/Program.cs`: the options, the store, the sink chosen by `NotificationLog__Target`, the
    claim deliverer, the dispatcher with whatever handlers are registered, and the consumer.
    `AddTeamPulseDefaults` and `/health` stay.
  - `dotnet test --project services/notification/TeamPulse.Notification.Tests` passes, including
    T009, T010 and the existing conformance and health tests.
- [X] T020 [P] Dispatcher queue forwarding tests (research R12) in `dispatcher/test/queues.test.ts`:
  `queueTargets` lists the queues of a routing file; startup fails for a queue target without
  `NOTIFICATION_QUEUE_URL`; an accepted entry matching a queue target is sent once per queue, after
  `PutEvents` answers, with the body of `contracts/queue-delivery.md` (equal to `toLambdaEvent`);
  a failing send is retried with the delivery settings and then logged as `event_forward_failed`
  with `final: true`; Lambda deliveries are unaffected. Use a test routing file, not
  `contracts/events/routing.json`, for these cases. Also, reading the real
  `contracts/events/routing.json` and `infra/local/elasticmq/elasticmq.conf` (FR-029): every queue a
  rule targets is declared in `elasticmq.conf` with a dead-letter queue, as `local-tables.test.ts`
  does for tables.
- [X] T021 [P] Dispatcher dead-letter listing by queue in `dispatcher/test/dead-letters.test.ts`:
  `queue=notification` reads `NOTIFICATION_DEAD_LETTER_QUEUE_URL`; exactly one of `function` and
  `queue` (otherwise `400`); the response names `queue`; a message without attributes lists
  `errorCode` and `errorMessage` as `null`.
- [X] T022 Dispatcher queue forwarding, after T020 and T021 (research R12):
  - `dispatcher/src/put-events.ts`: `AcceptedEntry.queues`, and an entry is returned when it
    matched a function or a queue.
  - `dispatcher/src/queues.ts` (new): `queueTargets`, `checkQueueTargets`, `queueUrl(name)`
    (`<QUEUE>_QUEUE_URL`) and `QueueForwarder`, logging `event_forwarded` and
    `event_forward_failed` (`data-model.md` §13).
  - `dispatcher/src/dead-letters.ts`: the `queue` parameter.
  - `dispatcher/src/server.ts`: check queue targets at startup, forward after answering, pass the
    queue dead-letter URLs to the listing. Don't touch `functions.ts` or `delivery.ts`.
  - `npm test -w @teampulse/event-dispatcher` passes.
- [X] T023 Verify the Loki label on the stack (research R9): `docker compose up -d --build --wait`,
  then send one OTLP log record with the resource attribute `teampulse.log_stream=notifications`
  to the collector from inside the Compose network, and query Loki for
  `{teampulse_log_stream="notifications"}`. If it isn't indexed, apply research R9's fallback in
  `OtlpNotificationSink` and T002's Loki config, and update `contracts/notification-delivery.md`.
  Either way, add "R19 Implementation findings" at the end of research.md (later tasks add to it)
  and record the result there.

**Checkpoint**: the worker starts on the stack, polls its queue, dead-letters anything it can't
read, and can deliver entries once; the dispatcher can forward to queues. `smoke all` still passes.

---

## Phase 3: User Story 1 - Daily reminder for habits not yet logged (Priority: P1) 🎯 MVP

**Goal**: every member with an active habit not logged on the run's day gets exactly one reminder
listing those habits, whatever order the habit events arrived in, however often the run comes.

**Independent Test**: spec US1's independent test, through `smoke notifications`'s reminder steps
(T036) and quickstart section 3.

### Tests for User Story 1

- [X] T024 [P] [US1] `ReminderPlanTests.cs` in `Notification.Tests/Unit/`: the open-habit rule of
  `data-model.md` §7 (active, `createdOn` on or before the day, no logged day), grouping per member,
  sorting by `habitId` and `userId`, members with nothing open omitted, tombstones without
  `createdOn` ignored.
- [X] T025 [P] [US1] `ProjectionOrderTests.cs` in `Notification.Tests/Integration/`: every order of
  `HabitCreated`, `HabitArchived`, `HabitCompleted` and repeats ends in the state of
  `data-model.md` §1 `HabitRecord.status` (inactive wins for good, with `HabitRecord.expiresAt`
  set), and `HabitRecord.createdOn` is the UTC date of `HabitCreated`'s `occurredAt`; an
  `ActivityLogged` before its habit's creation still records the day (`data-model.md` §2
  `LoggedDay.expiresAt` = date + 8 days, at 00:00 UTC). None of these events writes an entry.
- [X] T026 [P] [US1] `ReminderRunTests.cs` in `Notification.Tests/Integration/` (spec US1
  scenarios 1–6, FR-013): with members whose habits are logged done, logged missed, archived,
  completed, created after the day, and not logged, one run delivers exactly the expected reminders
  (identity `reminder:<userId>:<date>`, `about` the day, `openHabits` sorted); the same run again
  and a second run for the same day deliver nothing; a run 8 days old is `stale`, while a run
  exactly 7 days old still delivers (`data-model.md` §7 stale rule, `LoggedDay.expiresAt`); a
  future day works; 50 members are reminded with at most 8 claims in flight; a store outage half-way fails
  retryably and the retry reminds only the rest; `reminder_run_completed` carries counts only.
- [X] T027 [P] [US1] Dispatcher schedule tests in `dispatcher/test/schedules.test.ts` (contract
  [queue-delivery.md](contracts/queue-delivery.md)):
  - the schedules file is validated against `schedules.schema.json` (`data-model.md` §11
    `Schedule.expression` daily only, unique `Schedule.name`), and every target queue needs its URL,
    or startup fails;
  - reading the real `contracts/events/schedules.json` and `infra/local/elasticmq/elasticmq.conf`
    (FR-029): every queue a schedule targets is declared there;
  - `SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION` overrides the expression; `SCHEDULES_ENABLED=false`
    arms no timer;
  - the next fire time is the next UTC occurrence (before and after today's time, across midnight
    and month ends), with an injected clock;
  - a firing sends exactly the message in the contract, which validates against
    `envelope.schema.json` and `reminder-due.schema.json`, and logs `schedule_fired`;
  - `POST /_local/schedules/{name}/run`: `202` with the documented body and `scheduledAt` = the
    date at the schedule's time; `correlationId` honoured; `404` unknown schedule; `400` bad date or
    correlation ID; `503` when the queue fails; works with timers disabled.

### Implementation for User Story 1

- [X] T028 [P] [US1] `Worker/Rules/ReminderPlan.cs`: the pure rule of `data-model.md` §7. Makes
  T024 pass.
- [X] T029 [P] [US1] `Worker/Store/HabitRecords.cs` and `Worker/Store/LoggedDays.cs`: the commuting
  updates of `data-model.md` §1 (`HabitRecord.userId`, `HabitRecord.habitId`,
  `HabitRecord.activityType`, `HabitRecord.createdOn`, `HabitRecord.status`,
  `HabitRecord.expiresAt`) and the put of §2 (`LoggedDay.userId`, `LoggedDay.expiresAt`), plus the
  paged `Query` of `HABITS` and of `LOGGED#<day>`, all through `DynamoStore.WriteAsync` and
  `ReadAsync`.
- [X] T030 [US1] Handlers in `Worker/Handlers/`, after T028 and T029: `HabitCreatedHandler`,
  `HabitClosedHandler` (both close events), `ActivityLoggedHandler` and `ReminderDueHandler`
  (research R6: the day from `ReminderDueData.scheduledAt`, the stale rule, the plan, one claim per
  member through `NotificationDeliverer` with at most 8 in flight). Register them in
  `Worker/Program.cs`. Makes T025 and T026 pass.
- [X] T031 [US1] `dispatcher/src/schedules.ts` (new) and its wiring (research R10, R12), after T022:
  load `SCHEDULES_FILE` and validate each entry's `data-model.md` §11 `Schedule.name`,
  `Schedule.expression`, `Schedule.source`, `Schedule.detailType`, `Schedule.schemaVersion` and
  `Schedule.target` (against `schedules.schema.json`, plus unique names), apply overrides, arm one timer per schedule (re-armed after
  each firing), build the message of [queue-delivery.md](contracts/queue-delivery.md), send it with
  the forwarder's retries, and serve `POST /_local/schedules/{name}/run`. Add `SCHEDULES_FILE` and
  `SCHEDULES_ENABLED` to `dispatcher/src/config.ts`, and the route and startup step to
  `dispatcher/src/server.ts`. Check that `dispatcher/Dockerfile` copies `contracts/events/schedules*.json`.
  Makes T027 pass.
- [X] T032 [P] [US1] `smoke/notifications.ts` (new): `notificationEntries(query)` reading
  `{teampulse_log_stream="notifications"}` from Loki with the filters of
  [notification-delivery.md](contracts/notification-delivery.md), parsing each body and validating
  it against `contracts/notifications/notification-entry.schema.json` with `smoke/event-schema.ts`
  (extend it for `oneOf` and `const` if needed); `waitForEntries(...)` polling until a count or a
  timeout; `runSchedule(name, date, correlationId)` calling the dispatcher's run route; and
  `deadLetters('notification')`.
- [X] T033 [US1] Add `notifications` to `CHECK_NAMES` (after `challenges`) and `notifications-load`
  to `NAMED_ONLY_CHECK_NAMES` in `smoke/registry.ts`, with comments naming research R14 and R15.
- [X] T034 [US1] Route the reminder inputs (FR-001, research R11), after T030 and T022: add
  `habit-created-to-notification`, `habit-archived-to-notification`,
  `habit-completed-to-notification` and `activity-logged-to-notification` to
  `contracts/events/routing.json` (`data-model.md` §12), and update the dispatcher's tests that
  count or list the real file's rules.
- [ ] T035 [US1] Rebuild and check on the stack: `docker compose up -d --build --wait`; the
  dispatcher logs 9 rules and the armed schedule; `smoke dispatcher` and `smoke all` pass.
- [ ] T036 [US1] Reminder steps in `smoke/checks/notifications.ts` (new; FR-031), after T032 to
  T035: three fresh members with habits created through the Habit API; for a day two days ahead,
  seed `ActivityLogged` for some habits on the bus (done and missed), archive one habit and complete
  another through the API, then `runSchedule` for that day with a `smoke-notifications-…`
  correlation ID. Assert: one reminder for the member with open habits, listing exactly them; none
  for the member with everything logged or closed; a second `runSchedule` for the same day adds
  nothing; republishing the habit events (fetched from `/_local/events` by correlation ID) adds
  nothing.

**Checkpoint**: User Story 1 works end to end. Reminders are exact and never repeated, on demand and
on the daily schedule.

---

## Phase 4: User Story 2 - Personal milestone messages: streaks and badges (Priority: P1)

**Goal**: one streak message per habit milestone reached (the highest of a jump), and one badge
message per badge, never repeated.

**Independent Test**: spec US2's independent test, through `smoke notifications`'s milestone steps
(T044) and quickstart sections 2 and 4.

### Tests for User Story 2

- [X] T037 [P] [US2] `MilestonesTests.cs` in `Notification.Tests/Unit/`: both rules of
  `data-model.md` §6, at, below and above every threshold, jumps across several, zero, and the
  team rule's minimum group size (2 participants → none, 3 → the threshold) so US3 inherits a
  tested rule.
- [X] T038 [P] [US2] `MilestoneRecordTests.cs` in `Notification.Tests/Integration/`: the protocol of
  `data-model.md` §5 (`MilestoneRecord.highest`, `MilestoneRecord.pending`,
  `MilestoneRecord.claimToken`, `MilestoneRecord.leaseUntil`): a first milestone is delivered; a
  lower or equal one later delivers nothing; a jump delivers only the highest and the skipped ones
  never come; a live pending claim is retryable; a sink failure releases back to the previous
  `highest`; concurrent copies of one milestone write one entry.
- [X] T039 [P] [US2] `StreakMilestoneTests.cs` and `BadgeMessageTests.cs` in
  `Notification.Tests/Integration/` (spec US2 scenarios 1–4): a `StreakUpdated` reaching 3 delivers
  `streak-milestone` to the owner with `activityType` from the habit record, and without it when no
  record exists; 0 and below-threshold values write nothing at all; a redelivered or republished
  `BadgeAwarded` delivers one `badge-awarded` with `details.badgeId` only; a badge for a member the
  worker knows nothing else about still delivers.

### Implementation for User Story 2

- [X] T040 [P] [US2] `Worker/Rules/Milestones.cs`: both threshold lists and the minimum group size
  of `data-model.md` §6, as named constants. Makes T037 pass.
- [X] T041 [P] [US2] `Worker/Store/MilestoneRecords.cs`: claim, confirm and release of
  `data-model.md` §5, setting and clearing `MilestoneRecord.highest`, `MilestoneRecord.pending`,
  `MilestoneRecord.claimToken` and `MilestoneRecord.leaseUntil`, with the `ALL_OLD` reading on
  condition failure and the previous `MilestoneRecord.highest` kept for release. Extend `NotificationDeliverer` with a milestone path (one claim, several
  entries, one confirm) for US3's fan-out.
- [X] T042 [US2] `Worker/Handlers/StreakUpdatedHandler.cs` and `BadgeAwardedHandler.cs`, registered
  in `Program.cs`, after T040 and T041. Makes T038 and T039 pass.
- [X] T043 [US2] Route the milestone inputs, after T042: add `streak-updated-to-notification` and
  `badge-awarded-to-notification` to `contracts/events/routing.json` (`data-model.md` §12), and
  update the dispatcher's rule-count tests.
- [ ] T044 [US2] Milestone steps in `smoke/checks/notifications.ts`, after T043 and T036:
  - a fresh member logs a first done day through Tracking; within 10 s one `badge-awarded` entry
    with `first-step` and the request's correlation ID;
  - seed the two days before today as done on the bus for the same habit (`smoke/bus-seed.ts`); with
    today already done, the streak reaches 3: one `streak-milestone` with `milestone` 3;
  - publish the same `BadgeAwarded` and `StreakUpdated` again (from `/_local/events`): no new
    entries.

**Checkpoint**: User Stories 1 and 2 work. A walkthrough's first done day produces a visible
notification (SC-007).

---

## Phase 5: User Story 3 - Challenge updates for participants (Priority: P2)

**Goal**: a join confirmation for every joiner, and team milestones only for teams of 3 or more, to
each recorded participant, once.

**Independent Test**: spec US3's independent test, through `smoke notifications`'s challenge steps
(T050) and quickstart section 5.

### Tests for User Story 3

- [X] T045 [P] [US3] `ChallengeJoinedTests.cs` in `Notification.Tests/Integration/` (spec US3
  scenario 1, FR-017): one `challenge-joined` per member and challenge, with exactly the details of
  `data-model.md` §8; a participant item with `data-model.md` §3 `Participant.joinedOn` and
  `Participant.expiresAt` (`endDate` + 30 days); redelivery writes no second entry.
- [X] T046 [P] [US3] `GroupSizeTests.cs` in `Notification.Tests/Integration/` (scenarios 2–6,
  FR-018 to FR-020, SC-004): for `participants` 1, 2 and 3+ and several `percentComplete` values:
  below 3, nothing is read, written or delivered, and a later event with 3 announces only the
  highest milestone reached; at 3+, every recorded participant gets one `team-milestone` and
  nobody else does; a drop below a milestone and back delivers nothing; no entry names another
  member; a participant whose join arrives after the update misses only that announcement.

### Implementation for User Story 3

- [X] T047 [P] [US3] `Worker/Store/Participants.cs`: the put and the paged `Query` of
  `data-model.md` §3 (`Participant.joinedOn`, `Participant.expiresAt`).
- [X] T048 [US3] `Worker/Handlers/ChallengeJoinedHandler.cs` and
  `ChallengeProgressUpdatedHandler.cs`, registered in `Program.cs`, after T047 and T041: the
  group-size check first (`Milestones`), then the team milestone record, the participant query and
  one entry per participant. Makes T045 and T046 pass.
- [X] T049 [US3] Route the challenge inputs, after T048: add `challenge-joined-to-notification` and
  `challenge-progress-updated-to-notification` to `contracts/events/routing.json`
  (`data-model.md` §12), and update the dispatcher's rule-count tests.
- [ ] T050 [US3] Challenge steps in `smoke/checks/notifications.ts`, after T049: teams "Smoke
  Notifications A" (three new members per run) and "Smoke Notifications B" (two), created once like
  the `challenges` check's; the administrator creates a challenge for today with target 1; all
  five join and log a done day of its activity type. Assert: five `challenge-joined` entries; each
  A member's `team-milestone` entries end with one for 100 and `participants` 3, with no
  `notificationId` twice; no `team-milestone` entry for any B member.

**Checkpoint**: User Stories 1 to 3 work. No team figure ever goes to a team below 3.

---

## Phase 6: User Story 4 - Operator reads, follows and recovers notifications (Priority: P2)

**Goal**: entries are findable apart from operational logs, follow the request that caused them,
and a poison message is set aside at once without stopping the rest.

**Independent Test**: spec US4's independent test, through `smoke notifications`'s operator steps
(T055) and quickstart section 6.

### Tests for User Story 4

- [X] T051 [P] [US4] `CorrelationTests.cs` in `Notification.Tests/Integration/` (scenario 1): every
  entry carries its cause's `eventId`, `correlationId` and `traceId`; the worker's consumer span
  continues the envelope's `traceparent`; reminders carry the run's correlation ID.
- [X] T052 [P] [US4] `LogPrivacyTests.cs` in `Notification.Tests/Integration/` (FR-022 to FR-024,
  SC-005): drive every handler with events whose surrounding test data includes habit names,
  challenge names, emails and tokens, then run `SensitiveValueScan` over the recorded entries, the
  captured operational logs and the dead-letter queue's messages; check that operational log
  entries carry only the fields of `data-model.md` §13, never an entry's `details`.
- [X] T053 [P] [US4] Extend the worker's conformance coverage in
  `Notification.Tests/ConformanceTests.cs` or a new `EndpointEnumerationTests.cs` (scenario 2,
  FR-023): the host maps no endpoint except `/health`; every other path, with or without a token
  of any role, answers `404`.

### Implementation for User Story 4

- [X] T054 [US4] Make T051 to T053 pass, changing only what they show is wrong:
  - `Worker/NotificationTelemetry.cs`: the consumer span's parent is the envelope's `traceparent`.
  - `Worker/Delivery/NotificationEntry.cs`: `NotificationEntry.eventId`,
    `NotificationEntry.correlationId` and `NotificationEntry.traceId` (`data-model.md` §8) come from
    the causing envelope, and from the `ReminderDue` envelope for reminders.
  - `Worker/NotificationLog.cs`: only the fields of `data-model.md` §13.
  - `Worker/Messaging/DeadLetterSender.cs`: `ErrorMessage` names the check and the path, never a
    value (`data-model.md` §10).
  - `Worker/Program.cs`: no endpoint but `/health`.
  - Never-retry failures keep a single path, through `DeadLetterSender` (T009).
- [ ] T055 [US4] Operator steps in `smoke/checks/notifications.ts`, after T050 and T054:
  - publish a `HabitCreated` with invalid `data`, then a valid event; within 60 s the invalid one is
    in `/_local/dead-letters?queue=notification` with `errorCode` `InvalidEvent` and a message
    naming the property, and the valid one's entry still arrives within 10 s (SC-006);
  - every entry this run produced is found by `{teampulse_log_stream="notifications"} |
    userId="…"`, and none by `{service_name="notification"} |= "<notificationId>"` without the
    label (FR-021);
  - a search of Loki, the entries and the dead-letter listing for this run's habit names, challenge
    name, emails and tokens finds nothing (SC-005).

**Checkpoint**: all four user stories work. Operators can find, follow and recover notifications.

---

## Phase 7: Polish & cross-cutting concerns

- [X] T056 [P] Property test (SC-003, research R15) in
  `Notification.Tests/Integration/NotificationPropertyTests.cs`: at least 100 seeded random
  scenarios (members, habits, logs, closes, streak values, badges, joins, standing updates with 1–6
  participants), every event delivered twice in a shuffled order through the queue, then the
  run twice. Assert: no `notificationId` written twice; every member's highest streak and team
  milestone reached is announced; no team message for fewer than 3; reminders equal
  `ReminderPlan` over the final projection. `NOTIFICATION_PROPERTY_SEED` reruns one seed and every
  failure prints its seed.
- [ ] T057 `smoke/checks/notifications-load.ts` (FR-032, research R14):
  - SC-001, for `NOTIFICATIONS_LOAD_ACTIVE` fresh members (default 10) acting at once, each kind
    measured from the member's request to its entry in Loki, p95 ≤ 10 s, printed per kind:
    - join: each member joins one challenge created for the run; its `challenge-joined` entry;
    - badge: each logs a first done day through Tracking; its `badge-awarded` entry;
    - streak: after the badge, two earlier done days of the same habit are seeded on the bus
      (`smoke/bus-seed.ts`), measured from that publish to the `streak-milestone` entry with
      `milestone` 3 (seeding first would award the badge at seed time);
  - `NOTIFICATIONS_LOAD_MEMBERS` fresh members (default 50) with 2 habits each, half the habits
    seeded as logged for a day ahead; `runSchedule` for that day; require every expected reminder
    within 60 s (SC-002) and print the duration;
  - run on a freshly reset stack.
- [X] T058 [P] Update `README.md`: notifications and reminders (what triggers each kind, the minimum
  group size, delivery as log entries for operators only), reading them in Grafana with the LogQL of
  [notification-delivery.md](contracts/notification-delivery.md), triggering a run, the
  notification dead-letter listing, the walkthrough steps (SC-007) and the two new smoke checks.
- [X] T059 [P] Update `CLAUDE.md`: repository status (slice 8 is built), the Notification worker's
  layout (research R2) in "Service layout", the new pins, the ElasticMQ fixture, the dispatcher's
  queue forwarding, schedule and run route, the `notifications` and `notifications-load` smoke
  checks and their settings, `NOTIFICATION_PROPERTY_SEED`, and the Loki label.
- [X] T060 [P] Re-read `docs/architecture/system-design.md` D26 to D29 and sections 3, 4.3, 5, 6,
  9.1, 9.2 and 10 against what was built. Fix any drift there, in this feature's
  [contracts/](contracts/) or in the repository's root `contracts/`, before finishing.
- [ ] T061 Measure the worker's and the dispatcher's memory under `notifications-load`, and raise a
  Compose limit above `192M` only if needed. Check that `.github/workflows/ci.yml` runs the
  Notification container tests (ElasticMQ included). Record both in research.md R19.
- [ ] T062 Run every check and record the results in research.md R19 (SC-003 to SC-006):
  - `dotnet build` and `dotnet test` from `backend/`.
  - `npm run build`, `npm run lint` and `npm test` from the root.
  - `docker compose up -d --build --wait`, then `docker compose run --rm smoke`, `smoke
    notifications` and, on a freshly reset stack, `smoke notifications-load`.
- [ ] T063 Run [quickstart.md](quickstart.md) end to end on a fresh installation
  (`docker compose down -v` first), including the timed walkthrough (SC-007, under 10 minutes). Fix
  anything that doesn't match, in the code or in quickstart.md.

---

## Dependencies & execution order

### Phase dependencies

- **Setup (Phase 1):** no dependencies. T001–T004 can run together.
- **Foundational (Phase 2):** needs Setup, and blocks every story. T012, T013, T014 and T015
  have no dependency; T016 needs T015; T017 needs T014; T018 needs T012, T013 and T017; T019
  needs T016, T017 and T018. T022 needs T020 and T021. T023 needs T002, T003 and T017.
- **US1 (Phase 3):** needs Foundational. T030 needs T028 and T029; T031 needs T022; T034 needs T030;
  T036 needs T032–T035.
- **US2 (Phase 4):** needs Foundational; independent of US1's code, but its smoke steps (T044)
  extend T036's file and reuse its helpers.
- **US3 (Phase 5):** needs US2's `Milestones` (T040) and milestone records (T041).
- **US4 (Phase 6):** its .NET tests (T051–T053) and their fixes (T054) need only Foundational;
  its smoke steps (T055) need T054 and US3's smoke steps (T050).
- **Polish (Phase 7):** needs every story to be complete.

### User story dependencies

- **US1 (P1):** the MVP. It needs only Foundational.
- **US2 (P1):** needs only Foundational; can be built alongside US1.
- **US3 (P2):** builds on US2's milestone rule and record.
- **US4 (P2):** checks what US1–US3 deliver; its tests can start after Foundational.

### Within each story

- Tests first, and confirmed failing.
- Rules, then stores, then handlers, then routing rules, then smoke steps.
- `routing.json` grows in order: T034 (four rules) → T043 (two) → T049 (two).
- `smoke/checks/notifications.ts` grows in order: T036 → T044 → T050 → T055.

### Parallel opportunities

- **Setup:** T001–T004 together.
- **Foundational tests:** T005–T011 together. **Implementation:** T012, T013, T014 and T015
  together, then T016 and T017, then T018, then T019. The dispatcher track (T020, T021 → T022)
  runs beside the worker track.
- **US1:** tests T024–T027 together; then T028, T029 and T032 together; T031 beside T030.
- **US2:** tests T037–T039 together; then T040 and T041 together.
- **US3:** tests T045 and T046 together; T047 beside them.
- **US4:** tests T051–T053 together.
- **Polish:** T056, T058, T059 and T060 together.

---

## Parallel example: Foundational

```bash
# All foundational tests at once:
Task: "T005 DynamoStoreWriteTests"  ;  Task: "T006 JsonSchemaTests"
Task: "T007 EventReaderContractTests"  ;  Task: "T008 identity, entry, backoff and validator unit tests"
Task: "T009 QueueConsumerTests"  ;  Task: "T010 DeliveryClaimTests"  ;  Task: "T011 SinkTests"

# Then two tracks side by side:
Task: "T012 ElasticMqContainerFixture" + "T013 LoadJsonSchema" + "T014 WriteAsync" + "T015 readers" → "T016 messaging" + "T017 delivery" → "T018 test host" → "T019 wiring"
Task: "T020 queues.test.ts" + "T021 dead-letters.test.ts" → "T022 dispatcher queue forwarding"
```

---

## Implementation strategy

### MVP first (User Story 1 only)

1. Phase 1 (Setup) and Phase 2 (Foundational).
2. Phase 3 (US1): reminders from the habit projection, on the schedule and on demand.
3. **Stop and validate:** quickstart sections 1 and 3, plus `smoke notifications`.

### Incremental delivery

1. Foundation → US1 (reminders: the MVP).
2. + US2: streak and badge messages (the walkthrough's first visible notification).
3. + US3: join confirmations and team milestones, with the group size.
4. + US4: operator checks: correlation, privacy, dead-lettering on the stack.
5. Polish: property test, load check, docs and the full quickstart.

Each step leaves `dotnet test`, `npm test` and `smoke all` green.

---

## Notes

- [P] tasks touch different files and depend on no unfinished task.
- Commit only when the user asks (CLAUDE.md).
- Record any finding that changes a design decision in research.md R19. If it contradicts the
  system design, update its decision log first.
