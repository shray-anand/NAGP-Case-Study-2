# Implementation Plan: Notifications and Reminders

**Branch**: `007-notifications-reminders` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/007-notifications-reminders/spec.md`

## Summary

This slice turns the Notification skeleton into a queue worker. Eight bus events and a daily
schedule reach it through its own SQS queue. It keeps a small projection of members' habits, logged
days and challenge participants, and writes each notification once, as a structured log entry in a
stream only operators read.

| Part | What it delivers |
|---|---|
| **Routing and the queue** | Eight `<event>-to-notification` rules with the `notification` queue as target, the queue's dead-letter queue with a 5-receive redrive, and the `reminder-due-daily` schedule in a new contract file, `contracts/events/schedules.json` (new decision **D28**, research R10, R11) |
| **The worker** | `TeamPulse.Notification.Worker` as event handlers (D16): a long-polling consumer with bounded concurrency, strict readers mirroring each event schema, never-retry failures sent to the dead-letter queue by the worker itself, retryable ones backed off (R2 to R4) |
| **The store** | One DynamoDB table, `notification-reminders` (new decision **D26**): habit records, logged days, challenge participants, delivery claims and milestone records, every write a single commuting or conditional item write (R5, R6) |
| **Exactly one entry per notification** | A `notificationId` per notification and a claim protocol with a 30 s lease: no duplicate under redelivery or repeated runs, no loss on a crash (new decision **D29**, R7) |
| **Reminders** | The daily run: active habits created by the day, minus those with an entry that day, one reminder per member (R6) |
| **Milestones** | Streak (3, 7, 14, 30, 60, 100 days) and team (25, 50, 75, 100%) milestones, the highest reached announced once; team messages only when the event reports 3 or more participants, to each recorded participant (R8) |
| **Delivery** | A sink per environment (new decision **D27**): a dedicated OTLP logger with its own Loki label locally, `PutLogEvents` to `/teampulse/notifications` in AWS. The entry's schema is a new canonical contract (R9) |
| **Local platform** | The dispatcher forwards to queue targets, fires the schedule, and runs it on demand for a chosen day (`POST /_local/schedules/{name}/run`), in new modules that leave slice 7's files alone. ElasticMQ, the table and Loki's label config are declared in files (R12, R16) |
| **Verification** | Unit tests for the rules, schema-derived reader tests, DynamoDB Local and ElasticMQ integration tests, a property test over shuffled, repeated deliveries, dispatcher tests, the `notifications` smoke check (in `all`) and `notifications-load` (named only) (R15) |

## Technical Context

**Language/Version**: as slice 6 (C# 14 on .NET 10, TypeScript 6 on Node.js 26 with type
stripping). No new language. No frontend change.

**Primary Dependencies**: two new pins (research R1): `AWSSDK.SQS` 4.0.100.26 and
`AWSSDK.CloudWatchLogs` 4.0.108.2, both on `AWSSDK.Core` 4.0.103 like the EventBridge and DynamoDB
clients. The worker also uses `AWSSDK.DynamoDBv2` through `TeamPulse.BuildingBlocks.DynamoDb` and
the OpenTelemetry 1.20 packages already in BuildingBlocks. `TeamPulse.BuildingBlocks.Testing`
references `Testcontainers` 4.16.0 directly for ElasticMQ. The dispatcher uses its existing
`@aws-sdk/client-sqs` 3.1169.0 and `ajv`.

**Storage**:
- **`notification-reminders` (DynamoDB, owned by Notification):** five item kinds in one table,
  keys `pk` and `sk`, TTL `expiresAt` ([data model](data-model.md) sections 1 to 5). Created
  locally by the dispatcher from `infra/local/dynamodb/tables.json`, and by the CDK in slice 9.
- **`notification` and `notification-dlq` (SQS, ElasticMQ locally):** in
  `infra/local/elasticmq/elasticmq.conf`, with the redrive (data model section 10).
- **No relational store:** Notification has no Postgres database (system design section 3).

**Testing**:
- **Notification (xUnit v3):**
  - **Unit:** `Milestones`, `ReminderPlan`, identities, the entry builder against
    `notification-entry.schema.json`, the readers against schema-derived samples, options
    validators, the retry backoff.
  - **Integration:** DynamoDB Local and ElasticMQ fixtures. Every handler, projection order
    independence, the run, the claim protocol (concurrent copies, simulated crash, live lease), the
    group size, dead-lettering, redrive after a store outage, the property test (SC-003), the
    sinks, the privacy scan.
  - **Conformance:** the existing worker conformance and health tests.
- **BuildingBlocks:** `DynamoStore.WriteAsync` and the classification change; the
  `ElasticMqContainerFixture`.
- **Dispatcher (`node --test`):** queue targets, startup checks, forwarding with retries, the
  schedule's fire time and message, the run route, the dead-letter listing by queue.
- **Stack:** `notifications` (in `all`) and `notifications-load` (named only), reading entries from
  Loki. The `dispatcher` check's sample moves to an unrouted type.

**Target Platform**: as slice 6. The worker image keeps slice 2's shape (`aspnet:10.0.15-alpine3.24`,
`backend/` as build context), now copying `TeamPulse.BuildingBlocks.DynamoDb`. It runs as an ECS
service in AWS (slice 9).

**Project Type**: a backend worker's first real code, a small change to a shared .NET library, local
infrastructure changes and new contract files, inside the existing monorepo.

**Performance Goals**:
- A badge, streak or join entry in Loki within 10 s of the member's action, in 95% of cases, with 10
  members acting at once locally (SC-001).
- A run for 100 active habits of 50 members delivers every reminder within 60 s (SC-002).
- A never-retry message in the dead-letter queue within 1 minute (SC-006); in practice within a
  second of its receive.
- DynamoDB Local's 8–16 writes a second set the local figures. The slice adds 1 write per projection
  event and 2 per delivered notification, and none for events that notify nobody (R14).

**Constraints**:
- **Privacy:** entries hold opaque identifiers and categorical content only, enforced by typed
  builders and the entry schema's `additionalProperties: false`. Team figures only when the event
  reports 3 or more participants, only to that team's participants. Operational logs never repeat an
  entry's details. Entries are readable by operators only (R9, R18).
- **Ownership:** only the worker reads or writes `notification-reminders`. It calls no service and
  reads no other store (Principle II).
- **Parity:** the same image and code locally and in AWS. Endpoints, placeholder keys and the sink
  target come from configuration. The queue receives the same message shape from the bus, the
  local dispatcher and the schedule (R10).
- **Parallel slice 7:** dispatcher changes live in new modules (`queues.ts`, `schedules.ts`) plus
  small edits to `put-events.ts`, `dead-letters.ts` and `server.ts`. `functions.ts` and
  `delivery.ts` are untouched. `routing.json` is the one expected merge point (FR-026, R12).
- **Memory:** the worker within 192 MB, like the other services. The dispatcher stays at 192 MB
  unless measurement in tasks says otherwise.
- **Configuration:** environment only (data model section 14). No new secrets.

**Scale/Scope**:
- 0 HTTP operations. 1 new event type, 8 routing rules, 1 schedule.
- 1 DynamoDB table with 5 item kinds, 2 queues.
- 8 handlers, 2 sinks, 2 pure rule classes.
- 2 new dispatcher modules and 1 local route.
- 2 smoke checks.
- Hundreds of members, a few habits each, one reminder run a day.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | **Entries:** keyed by the member's opaque `userId`, with kinds, identifiers, dates, counts, milestones and activity types only. Typed builders and the canonical entry schema (`additionalProperties: false` at every level) make free text impossible, and the events carry none (R18). **Dedicated stream:** a Loki label locally, a log group in AWS, separate from operational logs (R9, the principle's one exception for logs). **Aggregates:** a team message needs 3 or more participants by the event's own count, is decided before anything is read or written, and goes only to that team's participants (R8). **Access:** no operation returns an entry; operators only. Managers and administrators get nothing. **Operational logs:** IDs, kinds, outcomes and counts only (data model section 13), scanned in tests and Loki |
| **II. Service Autonomy** | PASS | No new service. Notification owns `notification-reminders` and its two queues; it reads no other store and calls no service. Its projection comes only from published events. The dispatcher and the schedule are infrastructure. The DynamoDB library change is plumbing with no domain types (D24) |
| **III. Contract-First** | PASS | `reminder-due.schema.json`, `schedules.json` with its schema, and `notification-entry.schema.json` are committed in this phase, before any code. The routing rules land with the dispatcher's queue forwarding (R11). Contract tests: the readers against every consumed schema (R4), every entry the tests produce against the entry schema, the schedule message against the envelope and `ReminderDue`. Notification has no HTTP API, so no OpenAPI document |
| **IV. Event-Driven Processing** | PASS | Notifications are produced only by the asynchronous worker, never in a request. The worker is idempotent: projection writes commute, and every notification goes through a claim keyed by its identity, so redelivery, republishing and repeated runs write nothing new (R6, R7; SC-003). Its derived state is in DynamoDB |
| **V. Local–Cloud Parity** | PASS | One `docker compose up` runs it. ElasticMQ stands in for SQS, the dispatcher for EventBridge's queue targets and scheduled rule, DynamoDB Local for DynamoDB, Loki for the dedicated log group. Only configuration differs: endpoints, placeholder keys and `NotificationLog__Target`. The same message shape reaches the queue everywhere (R10) |
| **VI. Secure by Default** | PASS | No secrets. Least privilege in AWS (slice 9, system design 9.2 updated): the task role gets receive, delete and change visibility on its queue, `sqs:SendMessage` on its dead-letter queue, its table, and `logs:CreateLogStream` and `logs:PutLogEvents` on its log group; no read on any log group. The queue's policy admits only the eight rules and the schedule. The worker accepts no inbound traffic but the health check |
| **VII. Observable Services** | PASS | JSON logs on stdout and OTLP. The correlation ID and `traceparent` flow from the request through the bus and the queue into each entry and the worker's spans. Countable events: `event_processed` (with `outcome`), `event_rejected`, `event_processing_failed`, `notification_delivered`, `reminder_run_completed`, `delivery_claim_lost`, `event_forwarded`, `schedule_fired`. Queue depth is SQS's built-in metric for the system design's alarm; `/health` stays |
| **Platform constraints** | PASS | Notification is .NET with ASP.NET Core hosting (for `/health`) and a background consumer. The dispatcher change is Node infrastructure. No UI change |
| **Quality gates** | PASS (planned) | **Unit:** the milestone and reminder rules. **Contract:** readers, entries, the schedule message. **Authorization:** no route returns an entry (endpoint enumeration via the conformance test); team messages respect the group size for every team size. **Compose end to end:** `notifications`. **Docs:** README notifications section and walkthrough |

Nothing violates the constitution. The pieces beyond the simplest design are justified under
Complexity Tracking.

**Re-check after Phase 1:** PASS.
- **Data model:** every member item is keyed by opaque identifiers; no item holds a name or free
  text; logged days expire after 8 days, so the worker never keeps anyone's history; small teams
  leave no state.
- **Contracts:** the entry schema forbids extra members at every level and requires `participants
  ≥ 3` on team messages; `ReminderDue` carries a time only.
- **No new service, store type or language.**
- **System design:** four decisions added and six sections updated, all in this phase:
  - **D26:** Notification's state in one table, `notification-reminders` (section 3's row).
  - **D27:** the notification sinks (sections 5, 6 and 9.2).
  - **D28:** `ReminderDue` from a scheduled rule straight to the queue, defined in
    `schedules.json` (sections 4.3 and 9.1).
  - **D29:** Notification deduplicates notifications, not events (section 4.3).
  - **Section 4.3:** the catalog row for `ReminderDue` (`teampulse.scheduler`, `scheduledAt`), and
    the queue's redrive and dead-lettering.
  - **Section 10:** the new contract files.
- **Spec:** aligned in this phase: the "run processed late" edge case now says a run more than 7
  days old delivers nothing (R6).

## Project Structure

### Documentation (this feature)

```text
specs/007-notifications-reminders/
├── spec.md
├── plan.md               # this file
├── research.md           # Phase 0
├── data-model.md         # Phase 1
├── quickstart.md         # Phase 1
├── contracts/            # Phase 1: index + slice-specific interfaces
│   ├── README.md
│   ├── queue-delivery.md
│   └── notification-delivery.md
├── checklists/requirements.md
└── tasks.md              # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

The tree shows only what this slice adds or changes. Everything else is as slice 6 left it.

```text
contracts/
├── events/
│   ├── reminder-due.schema.json          # NEW (Phase 1, done)
│   ├── schedules.json                    # NEW (Phase 1, done): reminder-due-daily
│   ├── schedules.schema.json             # NEW (Phase 1, done)
│   └── routing.json                      # CHANGED: eight rules, with the queue forwarding task
└── notifications/
    └── notification-entry.schema.json    # NEW (Phase 1, done)

backend/
├── Directory.Packages.props              # + AWSSDK.SQS, AWSSDK.CloudWatchLogs, Testcontainers
├── building-blocks/
│   ├── TeamPulse.BuildingBlocks.DynamoDb/    # DynamoStore.WriteAsync; conditional failures
│   │                                         # pass through DynamoStoreFailure.Classify
│   ├── TeamPulse.BuildingBlocks.Testing/     # + ElasticMqContainerFixture (+ AWSSDK.SQS);
│   │                                         # EventAssertions skips schedules.schema.json
│   │                                         # (Phase 1, done: it isn't an event schema)
│   └── TeamPulse.BuildingBlocks.Tests/DynamoDb/   # WriteAsync, classification
└── services/notification/
    ├── Dockerfile                        # + TeamPulse.BuildingBlocks.DynamoDb
    ├── TeamPulse.Notification.Worker/
    │   ├── Program.cs                    # options, store, sink, consumer, handlers
    │   ├── Messaging/                    # QueueOptions(+Validator), QueueClientFactory,
    │   │                                 # QueueConsumer, MessageDispatcher, DeadLetterSender,
    │   │                                 # VisibilityHeartbeat, RetryBackoff, ProcessingOutcome
    │   ├── Events/                       # EventEnvelopeReader, ReadResult, EventCatalog,
    │   │                                 # HabitCreatedData, HabitClosedData, ActivityLoggedData,
    │   │                                 # StreakUpdatedData, BadgeAwardedData,
    │   │                                 # ChallengeJoinedData, ChallengeProgressUpdatedData,
    │   │                                 # ReminderDueData
    │   ├── Handlers/                     # IEventHandler + one handler per event
    │   ├── Rules/                        # Milestones, ReminderPlan
    │   ├── Store/                        # NotificationStoreMarker, HabitRecords, LoggedDays,
    │   │                                 # Participants, DeliveryClaims, MilestoneRecords
    │   ├── Delivery/                     # NotificationEntry, NotificationKind, NotificationIds,
    │   │                                 # NotificationDeliverer (claims), INotificationSink,
    │   │                                 # OtlpNotificationSink, CloudWatchNotificationSink,
    │   │                                 # NotificationLogOptions(+Validator)
    │   ├── NotificationLog.cs            # operational log events (data model section 13)
    │   ├── NotificationTelemetry.cs      # activity source for per-message spans
    │   └── TeamPulse.Notification.Worker.csproj   # + DynamoDb library, SQS, CloudWatchLogs
    └── TeamPulse.Notification.Tests/
        ├── Unit/                         # MilestonesTests, ReminderPlanTests, NotificationIdsTests,
        │                                 # EntryContractTests, EventReaderContractTests,
        │                                 # OptionsValidatorTests, RetryBackoffTests
        ├── Integration/                  # handler tests, ProjectionOrderTests, ReminderRunTests,
        │                                 # DeliveryClaimTests, GroupSizeTests, DeadLetterTests,
        │                                 # RedriveTests, NotificationPropertyTests, SinkTests,
        │                                 # LogPrivacyTests, NotificationWorkerFactory
        ├── ConformanceTests.cs, HealthTests.cs   # unchanged
        └── TeamPulse.Notification.Tests.csproj

infra/local/
├── event-dispatcher/
│   ├── src/put-events.ts                 # AcceptedEntry.queues
│   ├── src/queues.ts                     # NEW: queue targets, checks, QueueForwarder
│   ├── src/schedules.ts                  # NEW: schedules file, timers, the run route
│   ├── src/dead-letters.ts               # queue= parameter
│   ├── src/config.ts                     # SCHEDULES_FILE, SCHEDULES_ENABLED, queue URL helper
│   ├── src/server.ts                     # wiring and the /_local/schedules route
│   └── test/                             # queues, schedules, run route, dead letters by queue
├── dynamodb/tables.json                  # + notification-reminders
├── elasticmq/elasticmq.conf              # + notification (redrive), notification-dlq
├── loki/config.yaml                      # otlp_config: index teampulse.log_stream
└── smoke/src/
    ├── registry.ts                       # + notifications (in `all`), notifications-load (named only)
    ├── notifications.ts                  # NEW: Loki queries for entries, the run trigger
    ├── checks/{notifications.ts,notifications-load.ts}   # NEW
    └── checks/dispatcher.ts              # sample → teampulse.smoke / SmokeProbe (R11)

compose.yaml                              # notification: Queue__*, Reminders__*, NotificationLog__*;
                                          # dispatcher: NOTIFICATION_*_URL, SCHEDULE_*; smoke: load settings
.env.example                              # schedule override, NOTIFICATIONS_LOAD_*
README.md                                 # notifications and reminders, Grafana, the walkthrough
docs/architecture/system-design.md        # D26–D29, sections 3, 4.3, 5, 6, 9.1, 9.2, 10 (Phase 1, done)
CLAUDE.md                                 # status, commands, smoke checks, Notification layout
```

**Structure Decision**: the layout follows system design section 10 and the earlier slices'
precedents.
- **Notification** keeps its single `Worker` project with the event-handler folders of research R2
  (D16). Its only rules are pure classes in `Rules/`, unit-tested without a host. DynamoDB access
  sits in `Store/`, one class per item kind, through `DynamoStore<NotificationStoreMarker>`.
- **The sinks** are the only environment-specific code, chosen by configuration.
- **Contract files the dispatcher and the CDK both read** sit in `contracts/events/`, like
  `routing.json`. The entry schema, which only operators and tests read, gets its own folder.
- **Local-only behaviour** (forwarding, the schedule timer, the run route) stays in the dispatcher,
  in new modules.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| Claim protocol with a lease (R7, D29) | FR-009: no duplicate under redelivery or a repeated run, and no loss when the worker fails half-way | Recording after writing lets two concurrent copies both write; recording before writing loses the notification on a crash; an `eventId` marker doesn't catch a repeated run, which has a new `eventId` |
| Two notification sinks chosen by configuration (R9, D27) | Principle I's dedicated log group or label, with operational logs on stdout as every service's | One ECS container has one log driver, so a dedicated AWS group otherwise needs a FireLens sidecar per task; filtering one stream at query time isn't "dedicated" and can't be access-restricted |
| Hand-written strict readers with schema-derived tests (R4) | FR-007's schema check, with the schemas outside the `backend/` build context | A JSON Schema library needs the schemas in the image, so a build-context change here and in slice 9's CDK, plus a production dependency for nine small schemas |
| A schedules contract file and a local schedule stand-in with a run route (R10, R12, D28) | FR-002 and FR-025: a daily `ReminderDue` in AWS and locally, and on-demand runs for checks and demos | Scheduler's IDs fail the envelope check; a timer in the worker isn't the system design's scheduled rule and fires once per task; waiting for 17:00 UTC makes the walkthrough and smoke checks impossible |
| Participant projection (R8) | FR-018: team messages go to each participant, but `ChallengeProgressUpdated` names only the team | Publishing participant lists in the event would put individual membership on the bus for every consumer |
| Visibility heartbeat and shortened retries (R3) | A long reminder run must not be received twice while it runs; a short store outage shouldn't delay messages by minutes | A long fixed visibility timeout delays every retry; leaving it at 60 s lets a long run be picked up twice |
