# Implementation Plan: Event Pipeline and Streaks

**Branch**: `004-event-pipeline-streaks` | **Date**: 2026-11-30 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/004-event-pipeline-streaks/spec.md`

## Summary

This slice connects the event bus to its consumers and adds the first one, `streak-processor`,
which turns logged days into streaks the member sees.

| Part | What it delivers |
|---|---|
| **Routing and delivery** | `routing.json` gets its first rule (`ActivityLogged` → `streak-processor`). The local dispatcher now invokes Lambda handlers in-process with EventBridge-shaped events, after answering `PutEvents`, one independent delivery per target. It retries twice, as Lambda's async invoke does, then dead-letters to the function's own queue in ElasticMQ in Lambda's message format. `GET /_local/dead-letters` lists that queue without consuming it (research R2, R3, R16) |
| **Shared consumer module** | `@teampulse/lambda-shared` (`backend/lambdas/shared`): envelope and schema checks, with invalid events dead-lettered at once. Repeat detection with a processed-event record in the consumer's own table, in the same transaction as the change. That record also holds the outgoing events until the bus accepts them (D21). Publishing, JSON logging and trace propagation are in it too. Slices 6 to 8 write only `process` functions (R4, R5, R11) |
| **Streak processor** | A Node Lambda in Event Tracking's boundary. It keeps its own copy of each day's status in `tracking-streaks` (DynamoDB), resolves out-of-order changes by `occurredAt`, recomputes the current and longest streak, and publishes `StreakUpdated` only when a value changed. Optimistic `version` checks keep concurrent events for one habit correct (R6, R7) |
| **Streak rules** | One specification and one `cases.json` in `backend/services/tracking/streak-rules/`. The processor (TypeScript) and Tracking's read side (C#) are both tested against every case (FR-015, R7) |
| **Streak reads** | Tracking gains `GET /api/tracking/habits/{habitId}/streak` and `GET /api/tracking/streaks`, both with the member's `today`. They read DynamoDB directly with no Habit call, and give the same zero answer for "not yours", "doesn't exist" and "no streak yet". A missing store gives `503` (R8) |
| **App** | A `tp-streak` component and its tokens, and a `streak` slot on `tp-habit-card`. Streaks on the dashboard, the habit list and the habit page. After a log the app re-reads that habit's streak each second for up to 10 s. A failed read marks only the streak area unavailable (R13) |
| **Telemetry** | The dispatcher exports its own and the hosted functions' logs and spans over OTLP, so one click can be followed through `ActivityLogged`, the processor and `StreakUpdated` in Loki and Jaeger. Countable log events cover deliveries, retries, dead letters and processing outcomes (R11) |
| **Verification** | Rule cases on both sides. A property test with 100+ shuffled orderings with repeats. Integration tests on DynamoDB Local (Node and .NET Testcontainers). Contract tests for both reads and `StreakUpdated`. The privacy matrix. The `streaks` smoke check (in `all`) and `streaks-load` (named only) (R14) |

## Technical Context

**Language/Version**: as slice 4 (C# 14 on .NET 10, TypeScript 6 on Node.js 26 with type
stripping, Svelte 5 with SvelteKit 3). The first Lambda code is TypeScript on Node 26 (constitution:
event consumers use Node.js). No new language.

**Primary Dependencies** (new in this slice; pins in [research.md](research.md), R1):
- **.NET:** `AWSSDK.DynamoDBv2` 4.0.110.3 (Tracking's reads, same `AWSSDK.Core` as EventBridge) and
  `Testcontainers.DynamoDb` 4.16.0 (`BuildingBlocks.Testing`).
- **Node, Lambdas:** `@aws-sdk/client-dynamodb`, `@aws-sdk/lib-dynamodb`,
  `@aws-sdk/client-eventbridge` and `@aws-sdk/client-sqs` 3.1169.0, `ajv` 8.20.0 with
  `ajv-formats` 3.0.1 (already pinned), and `@opentelemetry/api` 1.10.0.
- **Node, dispatcher:** the same AWS clients, plus the OpenTelemetry SDK
  (`sdk-trace`, `context-async-hooks`, `resources` and `sdk-logs` 3.1.1, the OTLP HTTP exporters
  0.301.2, `semantic-conventions` 1.45.0).
- **Node, tests:** `testcontainers` 12.2.1.

**Storage**:
- **`tracking-streaks` (DynamoDB, owned by Event Tracking):** Streak, Day status and
  Processed-event items in one table, keys `pk` and `sk`, TTL `expiresAt`
  ([data model](data-model.md) sections 1 to 3). Created locally by the dispatcher from
  `infra/local/dynamodb/tables.json`, and by the CDK in slice 9.
- **`streak-processor-dlq` (SQS, ElasticMQ locally):** created by `infra/local/elasticmq/elasticmq.conf`.
- No change to any Postgres database. No migration.

**Testing**:
- **Lambdas (`node --test`):**
  - **Unit:** the rules against `cases.json`, and the property test (SC-002).
  - **Consumer module:** with fake AWS clients.
  - **Integration:** against DynamoDB Local in a `testcontainers` container. Redelivery (SC-003),
    concurrency, a crash before publish, and the envelope and schema checks on every published
    event (FR-027).
- **Dispatcher (`node --test`):** delivery, retries with an injected clock, the dead-letter format
  through a fake SQS client, independence, startup refusal and `/_local/dead-letters`.
- **Tracking (xUnit v3):**
  - **Unit:** `StreakSnapshot.CurrentOn` against `cases.json`, and `StreakDay`.
  - **Integration:** `WebApplicationFactory` with the new `DynamoDbContainerFixture`. Reads,
    validation, paging, `503`, the privacy matrix with every role (FR-028), endpoint enumeration,
    contract tests and the log scan.
- **App:** Vitest for `loadStreaks`, `watchStreak` and the unavailable state. `@stencil/vitest` for
  `tp-streak` and the card slot. The contrast test for the new tokens.
- **Stack:** the `streaks` smoke check (in `all`) and `streaks-load` (named only).

**Target Platform**: as slice 4. Tracking's image keeps its shape. The Lambda code runs inside
the dispatcher locally, and as a Node 26 Lambda (`nodejs26.x`) in AWS, bundled by the CDK in
slice 9.

**Project Type**: a web service change, two new Node packages (a shared module and one Lambda), a
local infrastructure change and the static SPA, inside the existing monorepo.

**Performance Goals**:
- A streak visible in the app within 5 s of logging, in 95% of cases (SC-001).
- With 10 members logging at once locally (50 on AWS), every `StreakUpdated` reaches the bus within
  10 s of its `ActivityLogged` (SC-004). DynamoDB Local's write throughput sets the local figure
  (research R17).
- An unprocessable event is in the dead-letter queue within 2 minutes (SC-005). With the local
  defaults, about 6 s.

**Constraints**:
- **Privacy:**
  - Streak reads are keyed by `sub` only, with an identical zero answer for anything not the
    caller's (FR-021).
  - No streak value, status, activity type or name in any log (data model section 9).
  - `StreakUpdated` carries IDs and counts only.
- **Ownership:** only `streak-processor` writes `tracking-streaks`. Tracking only reads its streak
  items. Neither calls another service (FR-018, FR-022).
- **Parity:**
  - The handler receives the same event shape and uses the same SDK calls locally and in AWS.
  - Endpoints come only from `AWS_ENDPOINT_URL_*` and `Streaks__ServiceUrl` (R9).
  - Retries and dead letters follow Lambda's async invoke (R3).
- **Memory:** the dispatcher goes from 128 MB to 192 MB. Tracking stays within 192 MB.
- **Configuration:** environment only. New settings are in data model section 10. There are no
  new secrets: the local AWS keys are placeholders (R9).

**Scale/Scope**:
- 2 new HTTP operations, both in Tracking.
- 1 new event type and 1 routing rule.
- 1 DynamoDB table with 3 item kinds, and 1 dead-letter queue.
- 2 new Node workspaces.
- 1 new library component, and a slot on an existing one.
- 3 app routes changed.
- 2 smoke checks.
- Hundreds of members, each with up to 50 active habits and at most one day item per habit per
  day.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | **Private data:** streaks are readable only by their owner, enforced in Event Tracking on every request: the DynamoDB key is built from the token's `sub`, and no operation takes a user identifier. **Not found vs. not yours:** another person's habit, an unknown habit and a habit with no data get byte-identical `200` zeros, so nothing confirms a habit exists (FR-021). Manager and administrator roles grant nothing. Teammates see no streaks. **Events:** `StreakUpdated` carries IDs and counts only, with `additionalProperties: false`. **Logs:** opaque IDs and counts only. No streak values, statuses or activity types, so nothing in a log says how one person is doing. Every test class scans logs, and the smoke check scans Loki (R8, R14, data model section 9) |
| **II. Service Autonomy** | PASS | No new service. `streak-processor` belongs to Event Tracking's boundary and touches only `tracking-streaks` and its own dead-letter queue, outside the VPC (D9, D14). Tracking reads its own table and never calls Habit for streaks. The dispatcher is infrastructure, not a service. The shared consumer module is plumbing with no domain types (section 7, D17) |
| **III. Contract-First** | PASS | `tracking.yaml` (two operations), `streak-updated.schema.json` and the routing rule are committed in this phase, before any code. Contract tests cover both reads and every published `StreakUpdated` (envelope plus event schema, `x-source`, `x-detail-type`). The app's types are generated from the YAML |
| **IV. Event-Driven Processing** | PASS | Streaks are computed only by the asynchronous consumer of `ActivityLogged`, never in the logging request (FR-016). They are stored in DynamoDB, as the principle assigns high-throughput derived data. The consumer is idempotent: a processed-event record committed with the change makes a redelivery a no-op (SC-003). Out-of-order changes resolve by `occurredAt`, so any delivery order gives the same streak (SC-002). The consumer outbox (D21) ensures no `StreakUpdated` is lost |
| **V. Local–Cloud Parity** | PASS | One `docker compose up` still runs everything. EventBridge rules plus Lambda map to the dispatcher (now delivering), SQS to ElasticMQ and DynamoDB to DynamoDB Local. The Lambda handler gets EventBridge's event shape and uses the same SDK calls. Only `AWS_ENDPOINT_URL_*`, placeholder keys and `Streaks__ServiceUrl` differ. Retries and the dead-letter format copy Lambda's async invoke. The local limitations (pending retries and ElasticMQ messages lost on restart) are documented |
| **VI. Secure by Default** | PASS | No new secrets. The placeholder AWS keys exist only on the Compose network (R9). Both new operations require a session, and endpoint enumeration proves it. Least privilege in AWS (slice 9, recorded in system design 9.2): the Tracking task role only reads `tracking-streaks`. The `streak-processor` role gets its table, `events:PutEvents` and `sqs:SendMessage` on its own dead-letter queue (D22). No Lambda runs in the VPC |
| **VII. Observable Services** | PASS | Structured JSON logs from the dispatcher and the consumer, now also exported to Loki. The correlation ID and `traceparent` flow from the request through `ActivityLogged`, the delivery and the processor into `StreakUpdated` (FR-010, US4). Countable events cover deliveries, failures, retries, dead letters and processing outcomes. Dead-letter queue depth comes from SQS in AWS and `/_local/dead-letters` locally (FR-030). Tracking's `streak_read_failed` feeds the API-failure signals |
| **Platform constraints** | PASS | Event Tracking stays .NET and ASP.NET Core, in the domain-model layout (D16): `Domain/Streaks`, `Application/Streaks`, `Infrastructure/Streaks`, `Api/Streaks`. The consumer is a Node.js Lambda. The app uses Svelte 5 runes only and stays a static build. The reusable streak display and its tokens are in the Stencil library. New pins will be recorded in CLAUDE.md |
| **Quality gates** | PASS (planned) | **Unit:** the streak rules on both sides against one case file, plus a property test. **Contract:** both reads and `StreakUpdated`. **Authorization:** the privacy matrix with member, manager and administrator tokens (FR-028, SC-006). **Compose end to end:** the `streaks` smoke check. **Docs:** a README streaks section, dead-letter inspection, and the updated `tracking.yaml` |

Nothing violates the constitution. The extra pieces beyond the simplest design are justified
under Complexity Tracking.

**Re-check after Phase 1:** PASS.
- **Data model:** one table owned by Event Tracking. Every item key starts from the owner's `sub`
  or the consumer's name. No other service's data.
- **Contracts:** neither read takes a user identifier, and no response carries an owner. The
  answer for another person's habit is indistinguishable from "no data". `StreakUpdated` holds no
  free text.
- **No new service, store type or language.** DynamoDB, SQS and Lambda are in the system design
  from the start.
- **System design:** two decisions added and three sections updated, all in this phase.
  - **D21:** the consumer outbox inside the idempotency marker (clarification Q2).
  - **D22:** a dead-letter queue per Lambda, and consumers dead-letter never-retry events
    themselves. The Lambda IAM row gains `sqs:SendMessage` on its own queue.
  - **Section 4.3:** the meaning of `StreakUpdated.currentStreak`, and the delivery details.
  - **Section 7:** the shared consumer module's responsibilities.
  - **Section 9.1:** the dispatcher's delivery, retries, table bootstrap, telemetry export,
    `/_local/dead-letters` and local limitations.
- **Spec:** FR-013 and one edge case now say that a missed day logged after the latest done day
  ends the current streak. That matches US1's independent test, which expects 0 after a missed
  day (research R7).

## Project Structure

### Documentation (this feature)

```text
specs/004-event-pipeline-streaks/
├── spec.md
├── plan.md               # this file
├── research.md           # Phase 0
├── data-model.md         # Phase 1
├── quickstart.md         # Phase 1
├── contracts/            # Phase 1: index + slice-specific interfaces
│   ├── README.md
│   ├── dispatcher-delivery.md
│   ├── consumer-module.md
│   ├── ui-components.md
│   └── web-routes.md
├── checklists/requirements.md
└── tasks.md              # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

The tree shows only what this slice adds or changes. Everything else is as slice 4 left it.

```text
contracts/
├── openapi/tracking.yaml                 # CHANGED: getStreak, listStreaks (Phase 1)
└── events/
    ├── streak-updated.schema.json        # NEW (Phase 1)
    └── routing.json                      # CHANGED: first rule (Phase 1)

package.json                              # workspaces + backend/lambdas/shared, backend/lambdas/streak-processor

backend/
├── Directory.Packages.props              # + AWSSDK.DynamoDBv2, Testcontainers.DynamoDb
├── building-blocks/TeamPulse.BuildingBlocks.Testing/
│   └── DynamoDbContainerFixture.cs       # NEW: one DynamoDB Local per assembly, a table per class
├── services/tracking/
│   ├── streak-rules/                     # NEW: the rules, written once (FR-015)
│   │   ├── README.md                     # the specification
│   │   └── cases.json                    # shared example cases (data model section 4)
│   ├── TeamPulse.Tracking.Api/
│   │   ├── Domain/Streaks/               # StreakSnapshot (+ CurrentOn), StreakDay
│   │   ├── Application/
│   │   │   ├── Abstractions/             # + IStreakQueries, StreakStoreUnavailableException
│   │   │   ├── Streaks/Queries/          # GetStreak, ListStreaks query + handler
│   │   │   ├── Streaks/Models/           # StreakModel
│   │   │   ├── Validation/               # + today rule
│   │   │   └── TrackingLog.cs            # + streak_read_failed
│   │   ├── Infrastructure/Streaks/       # DynamoStreakQueries, StreaksOptions + validator,
│   │   │                                 # client registration (Streaks__ServiceUrl → placeholder creds)
│   │   └── Api/Streaks/                  # StreakEndpoints; Contracts/StreakResponse
│   └── TeamPulse.Tracking.Tests/
│       ├── Unit/                         # StreakSnapshotCasesTests (cases.json), StreakDayTests
│       └── Integration/                  # StreakReadTests (+ contract shapes), StreakPrivacyTests,
│                                         # StreakStoreOutageTests; + EndpointEnumeration, LogPrivacy
└── lambdas/                              # NEW (system design section 10)
    ├── shared/                           # @teampulse/lambda-shared (contracts/consumer-module.md)
    │   ├── package.json
    │   ├── src/{index,consumer,envelope,processed-events,publisher,dead-letter,logger,tracing,config}.ts
    │   └── test/                         # node --test, fake AWS clients
    └── streak-processor/                 # @teampulse/streak-processor
        ├── package.json
        ├── src/{handler,streak-rules,streak-store}.ts
        └── test/                         # rules + cases.json, property test, DynamoDB Local
                                          # integration (testcontainers), contract checks

frontend/
├── ui-components/
│   ├── src/components/tp-streak/         # NEW + spec
│   ├── src/components/tp-habit-card/     # + streak slot
│   ├── src/tokens/{tokens.css,contrast.test.ts}  # + --tp-color-streak-*
│   └── src/index.html                    # preview
└── web/src/
    ├── lib/api/client.ts                 # + trackingApi.getStreak, listStreaks
    ├── lib/streaks.ts                    # NEW: loadStreaks, watchStreak
    ├── routes/(app)/+page.svelte         # dashboard streaks + watch after log
    ├── routes/(app)/habits/+page.svelte, habits/[habitId]/+page.svelte
    └── tests/                            # streaks, dashboard, list, detail

infra/local/
├── event-dispatcher/
│   ├── Dockerfile                        # + backend/lambdas, contracts, infra/local/dynamodb
│   ├── package.json                      # + AWS SDK clients, OpenTelemetry SDK, streak-processor
│   ├── src/{functions,delivery,dead-letters,local-tables,telemetry,config}.ts   # NEW
│   ├── src/{server,put-events}.ts        # deliver after accept; /_local/dead-letters; startup
│   └── test/                             # delivery, retries, dead letters, startup, routing
├── dynamodb/tables.json                  # NEW: tracking-streaks
├── elasticmq/elasticmq.conf              # NEW: streak-processor-dlq
└── smoke/src/
    ├── registry.ts                       # + streaks (in `all`), streaks-load (named only)
    ├── checks/{streaks.ts,streaks-load.ts}   # NEW
    └── checks/dispatcher.ts              # routed sample → unrouted type

compose.yaml                              # dispatcher env, depends_on, 192M; elasticmq conf;
                                          # tracking Streaks__ServiceUrl
.env.example                              # new optional settings
README.md                                 # streaks, dead-letter inspection, local limitations
docs/architecture/system-design.md        # D21, D22, sections 4.3, 7, 9.1, 9.2 (done in Phase 1)
CLAUDE.md                                 # pins, lambdas workspaces and commands, smoke checks,
                                          # DynamoDB wording of the data-access rule, status
```

**Structure Decision**: the layout follows system design section 10.
- **Event Tracking** stays one project in the domain-model layout (D16). The read-side lapse rule
  is a pure domain method with plain unit tests. DynamoDB access sits behind an application
  port, like slice 4's `IEntryQueries`.
- **Lambdas** live in `backend/lambdas/`, each an npm workspace, with the shared module imported
  by package name (R12). The streak rules' specification and cases sit with the Tracking service
  that owns them, and both implementations read them from there.
- **Local-only behaviour** (delivery, retries, table bootstrap, inspection) stays in the
  dispatcher, which is infrastructure (Principle II). Nothing local-only enters a service or a
  Lambda.
- **App:** each page still owns its state as runes. Streak fetching and watching are plain
  functions in `#lib/streaks.ts`.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| Consumer outbox in the processed-event record (D21, R5) | Clarification Q2 and FR-009: a `StreakUpdated` must not be lost when the processor fails between saving and publishing | Recording the event as processed with no pending publish makes the redelivery a no-op, so the event is lost forever. Publishing before the commit can announce a change that never committed |
| Per-day status copy in the consumer's table (R6) | FR-014 and SC-002: the same streak whatever order changes arrive in, and corrections that lower the longest streak. The consumer may not read Tracking's Postgres (Principle II, D9) | Incrementing counters per event is order-dependent and can't undo a correction. Reading `activity_entries` from the Lambda needs VPC placement (D14) |
| Optimistic `version` on the Streak item, with in-handler re-runs (R5, R6) | Two events for one habit can be processed at the same time, and both would otherwise compute from a stale read | Reserved concurrency of 1 serialises all members' events and still can't stop the local dispatcher's parallel deliveries |
| Dead-lettering invalid events from the consumer (D22, R3) | FR-004: events that can never succeed go to the dead-letter queue without retries | Lambda's async invoke can't be told to skip retries. Throwing means three pointless attempts, minutes apart in AWS |
| Retries, dead letters and table bootstrap in the dispatcher (R2, R3, R10) | FR-004, FR-005 and Principle V: the local stack must show the same delivery behaviour, and the Lambda's table must exist before use | LocalStack is ruled out (D4). A Lambda emulator container per function costs memory and an image. A one-shot table-creation container brings back slice 2's init-container problems |
| OpenTelemetry SDK in the dispatcher (R11) | US4 and FR-010: one click followed through the consumer in Loki and Jaeger. Slice 4 noted the dispatcher's logs don't reach Loki | Collector `filelog` depends on the host's Docker data path, which differs between WSL, Docker Desktop and CI. Logs only on stdout can't be searched in Grafana |
| `GET /_local/dead-letters` (R16) | FR-006 and SC-005: the operator and the smoke checks must list dead letters with their reason, without consuming them | ElasticMQ's UI shows counts only. A `ReceiveMessage` that deletes would destroy the evidence |
| App polling for up to 10 s after a log (R13) | FR-024 and SC-001: the asynchronously computed streak must appear without a reload | Push (SSE or WebSockets) needs a long-lived connection through CloudFront and the ALB. Computing in the app is a third implementation of the rules |
