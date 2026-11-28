# Implementation Plan: Habits and Activity Logging

**Branch**: `003-habits-activity-logging` | **Date**: 2026-11-28 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/003-habits-activity-logging/spec.md`

## Summary

This slice builds the Habit and Event Tracking services, the transactional outbox they publish
through, and the habit pages of the app.

| Part | What it delivers |
|---|---|
| **Habit service** | Private and team-shared habits: create, list with search and filters, read, edit, complete, archive, and the team's shared list. A `Habit` aggregate guards the status machine, the fixed activity type and the 50-active limit. One access rule, `HabitAccess`, decides owner, teammate or not found, and never looks at the role (research R7, R8) |
| **Event Tracking service** | One entry per habit per day, logged as done or missed and changeable within a 7-day window, plus the caller's own history with filters. Before storing, it asks Habit about the habit with the caller's own token: the first real cross-service use of an Identity session (R9 to R12) |
| **Outbox** | In `TeamPulse.BuildingBlocks.Persistence` (D20): events are recorded in the same transaction as the change, then a background publisher sends them to EventBridge (`PutEvents`, `SKIP LOCKED`, capped backoff). Locally the target is the slice 2 dispatcher. `HabitCreated`, `HabitArchived`, `HabitCompleted` and `ActivityLogged`, with schemas in `contracts/events/` (R3 to R6) |
| **Platform additions** | `Result<T>`, failures and their ProblemDetails mapping move to BuildingBlocks with two new kinds (403, 503). `EventEnvelope<TData>` is added (D17). Test plumbing: the Postgres fixture, a recording event bus and event-schema checks. The dispatcher gets a local read-only `GET /_local/events` (R2, R15, R17) |
| **App** | Dashboard "Today" with done and missed controls and the progress ring. `/habits`, `/habits/new`, `/habits/[habitId]`, `/habits/team` and `/habits/history`, with reactive filters kept in the URL. "Habits" in the navigation for every role. Two new library components, `tp-status-badge` and `tp-habit-card`, with status tokens (R13, R14) |
| **Verification** | Unit tests for the aggregates and the window. Integration tests on a real Postgres with a fake bus: the outbox under outage, restart and two publishers. Contract tests for both APIs and all four events. The privacy matrix. Log and event privacy scans. The `habits` and `habits-load` smoke checks (R15) |

## Technical Context

**Language/Version**: as slice 3 (C# 14 on .NET 10, TypeScript 6 on Node.js 26, Svelte 5 with
SvelteKit 3). No new language.

**Primary Dependencies** (new in this slice; pins in [research.md](research.md), R1):
- **`AWSSDK.EventBridge` 4.0.101.12:** the outbox publisher's `PutEvents` client, against the
  dispatcher locally and EventBridge in AWS (R4, R5).
- Everything else is slice 3's: EF Core 10 with Npgsql for both new databases,
  `Testcontainers.PostgreSql` (now referenced by `BuildingBlocks.Testing`), `openapi-typescript`
  for two more contracts. The Tracking → Habit call uses `HttpClient` with no resilience package.

**Storage**:
- **`habit` database:** `habits` and `outbox_messages`.
- **`tracking` database:** `activity_entries` and `outbox_messages`.

Both databases are provisioned since slice 2 and managed by EF Core migrations applied at
startup ([data-model.md](data-model.md)). No DynamoDB use yet (`tracking-streaks` is slice 5).

**Testing**:
- **.NET:** xUnit v3.
  - **Unit:** the `Habit` and `ActivityEntry` aggregates, the value objects, `HabitAccess`,
    `LoggingWindow`, the outbox backoff and envelope, and the failure mapping.
  - **Integration:** `WebApplicationFactory` against a Testcontainers PostgreSQL 18.6, with one
    container per assembly and one database per class. The fixture moves to
    `BuildingBlocks.Testing`. `RecordingEventBus` replaces EventBridge, and `FakeHabitApi`
    replaces Habit in Tracking's tests.
  - **Contract:** slice 2's comparer and slice 3's `ContractSchema` for both APIs, plus event
    `Detail`s checked against the envelope and event schemas.
  - **Privacy:** the access matrix and endpoint enumeration (FR-034). Factories scan captured
    logs and recorded events for every name, description and token used (SC-007).
- **App:** Vitest for the date helpers, the filter and URL round trip, the history join, the
  dashboard count and the 503 retry message. `@stencil/vitest` for the two components, and the
  contrast test for the new tokens.
- **Stack:** the new `habits` smoke check, which also runs in `all`, and the named-only
  `habits-load` check.

**Target Platform**: as slice 2. The Habit and Tracking images keep their shape and run locally
and on ECS Fargate.

**Project Type**: two web services, a shared library addition and the static SPA, inside the
existing monorepo.

**Performance Goals**:
- 95% of day-logs under 2 s with 50 at once, including the Habit lookup (SC-003).
- Events reach the bus within 10 s while it is up (SC-004), and within 1 minute after a 2-minute
  outage ends (SC-005).
- Filter changes show results within 1 s (SC-008).

**Constraints**:
- **Privacy:** no habit name, description or token in any event, log, metric or error (FR-025,
  FR-036).
- **Data ownership:** each service reads only its own database. Tracking learns about habits only
  through Habit's API (FR-037).
- **Configuration:** environment only. New settings are in data model section 7. There are no new
  secrets.
- **Memory:** both containers stay within 192 MB.
- **Parity:** local and AWS differ only in `Events__ServiceUrl` (set locally, unset in AWS), the
  credentials that follow from it, `Database__SslMode`, and where secrets come from.

**Scale/Scope**:
- 8 HTTP operations: 6 in Habit, 2 in Tracking.
- 4 event types.
- 4 tables: 2 domain tables and 2 outbox tables.
- 5 new app routes, plus the dashboard change.
- 2 library components.
- Hundreds of users, each with up to 50 active habits and one entry per habit per day.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | **Private data:** private habits and every activity entry are readable only by their owner, enforced in the owning service on every request (`HabitAccess`; `owner_id = sub` on every entry query). **Team-shared data:** readable only by members of the owner's team, decided by `team_id` and never by role, so a manager's managed team and the admin role grant nothing (FR-012). No response carries an owner identifier. No operation takes a user identifier. **Events:** IDs and categorical fields only. `additionalProperties: false` keeps free text out, and the tests search every recorded event for names. **Logs:** opaque IDs only, scanned in every test class and in Loki by the smoke check (R7, R15, R16) |
| **II. Service Autonomy** | PASS | No new service. Habit and Tracking each use only their own database and user. Tracking learns about a habit only through `GET /api/habits/{id}`, the one sync call the system design allows (section 4.2), and stores no habit name. BuildingBlocks gains plumbing only: `Result<T>`, the failure mapping, the envelope and the outbox. Event `data` records and DTOs stay in their services (D17) |
| **III. Contract-First** | PASS | `habit.yaml`, `tracking.yaml` and the four event schemas are written in this phase, before any code. Contract tests compare the served APIs with the YAML, check every response body (`ContractSchema`), and check every published event against `envelope.schema.json` and its event schema, including `x-source` and `x-detail-type`. The app's types are generated from the YAML |
| **IV. Event-Driven Processing** | PASS | Entries are persisted in Tracking's relational database first and published afterwards through the transactional outbox (D10). The event row commits with the change, and the publisher retries until the bus accepts it. Streaks, badges and analytics are not computed in the request path: they wait for slices 5 to 7. Redelivery keeps the same `eventId`, so the idempotent consumers in later slices can deduplicate |
| **V. Local–Cloud Parity** | PASS | The same images and the same AWS SDK code run under Compose and on ECS. Only `Events__ServiceUrl` points the client at the dispatcher locally, and the dispatcher speaks `PutEvents` (D4). Migrations run in each service at startup, so there's no extra deployment step. The inspection endpoint is in the local stand-in only, not in a service |
| **VI. Secure by Default** | PASS | No new secrets. Database passwords have come from `secrets-init` since slice 2, and from Secrets Manager in AWS. No AWS keys locally: anonymous credentials are used only when a local endpoint is configured (R5). In AWS, Habit and Tracking task roles get `events:PutEvents` only (section 9.2). Every endpoint requires a session, and an enumeration test proves it. The forwarded token keeps authorization in Habit. `Database__SslMode` defaults to `Require` |
| **VII. Observable Services** | PASS | Structured audit events for habits and entries. `habit_lookup_failed` and `event_publish_failed` warnings can be counted by CloudWatch metric filters. The envelope carries the request's correlation ID and `traceparent`, and the publisher's span links to them, so a member's click can be followed to the bus (FR-027). `/health` stays a liveness probe |
| **Platform constraints** | PASS | .NET and ASP.NET Core for both services, in the domain-model layout (D16): `Domain/`, `Application/`, `Infrastructure/`, `Api/`. Svelte 5 runes only, with page state in `$state` and `$derived`. The app is still a static build. Reusable UI (habit card, status badge) and the status tokens go in the Stencil library. The new pin will be recorded in CLAUDE.md |
| **Quality gates** | PASS (planned) | **Unit:** aggregates, the window and the outbox rules. **Contract:** both APIs and all four events. **Authorization:** the access matrix, entry privacy and endpoint enumeration, including manager and admin refusals (FR-034). **Compose end to end:** the `habits` smoke check. **Docs:** the README habits section, the walkthrough and both contracts |

Nothing violates the constitution. The extra pieces beyond the simplest design are justified
under Complexity Tracking.

**Re-check after Phase 1:** PASS.
- **Data model:** adds only tables owned by Habit and Tracking. The outbox table is per database,
  not shared.
- **Contracts:** no operation takes a user identifier. No response or event shape carries an
  owner, a name in an event, or another person's entry.
- **No new service, store or language.** `AWSSDK.EventBridge` is the AWS SDK that D4 already
  assumes.
- **System design:** one decision added and four documentation updates, all made in this phase.
  - **D20:** the outbox and its EventBridge publisher live in `TeamPulse.BuildingBlocks.Persistence`,
    and the envelope lives in `TeamPulse.BuildingBlocks`. Section 7 had listed the outbox under
    the core library, which would drag EF Core into Insight and Notification (D18). The log entry
    was added before any code, as the constitution requires.
  - **Section 7:** the library lists now match D20 and R2.
  - **Section 4.4:** the sequence diagram shows `PUT /api/tracking/habits/{id}/entries/{date}`
    instead of `POST /api/tracking/activities` (R11).
  - **Section 8:** the habit sub-routes.
  - **Section 9.1:** the dispatcher's local inspection endpoint.

## Project Structure

### Documentation (this feature)

```text
specs/003-habits-activity-logging/
├── spec.md
├── plan.md               # this file
├── research.md           # Phase 0
├── data-model.md         # Phase 1
├── quickstart.md         # Phase 1
├── contracts/            # Phase 1: index + slice-specific interfaces
│   ├── README.md
│   ├── web-routes.md
│   ├── ui-components.md
│   └── dispatcher-local-events.md
├── checklists/requirements.md
└── tasks.md              # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

The tree shows only what this slice adds or changes. Everything else is as slice 3 left it.

```text
contracts/
├── openapi/habit.yaml                    # CHANGED: six operations, canonical ActivityType (Phase 1)
├── openapi/tracking.yaml                 # CHANGED: two operations (Phase 1)
└── events/{habit-created,habit-archived,habit-completed,activity-logged}.schema.json  # NEW (Phase 1)

backend/
├── Directory.Packages.props              # + AWSSDK.EventBridge
├── building-blocks/
│   ├── TeamPulse.BuildingBlocks/
│   │   ├── Application/                  # NEW (moved from Identity, R2): Result<T>, Failure,
│   │   │                                 # FailureKind (+ Forbidden, Unavailable), FieldErrors,
│   │   │                                 # PageRequest, FailureResults (→ ProblemDetails)
│   │   ├── Contracts/EventEnvelope.cs    # NEW (D17)
│   │   └── Telemetry/TelemetrySetup.cs   # + TeamPulse.Outbox activity source
│   ├── TeamPulse.BuildingBlocks.Persistence/
│   │   └── Outbox/                       # NEW (D20, R3–R5): OutboxMessage + mapping
│   │                                     # (AddTeamPulseOutbox), IOutbox, OutboxSignal,
│   │                                     # OutboxPublisher<TContext>, OutboxOptions, EventsOptions,
│   │                                     # IEventBusClient, EventBridgeBusClient, OutboxLog,
│   │                                     # OutboxSetup (AddTeamPulseOutbox<TContext>)
│   ├── TeamPulse.BuildingBlocks.Testing/
│   │   ├── PostgresContainerFixture.cs, TestDatabase.cs   # moved from Identity tests (R15)
│   │   ├── RecordingEventBus.cs          # NEW: fake IEventBusClient with failure injection
│   │   └── ContractSchema.cs             # + LoadEventSchema(name) (R6)
│   └── TeamPulse.BuildingBlocks.Tests/   # + Application/FailureResultsTests, Outbox/ unit tests
├── services/identity/                    # uses the moved Result/Failure types and the shared
│                                         # Postgres fixture; no behaviour change
├── services/habit/
│   ├── TeamPulse.Habit.Api/              # domain-model layout (D16)
│   │   ├── Program.cs
│   │   ├── Domain/
│   │   │   ├── Common/      # AggregateRoot (domain events), IDomainEvent, DomainException, DomainRule, Text
│   │   │   └── Habits/      # Habit aggregate (+ AccessFor), HabitAccess, HabitName, HabitDescription,
│   │   │                    # ActivityType, Visibility, HabitStatus, Events/, IHabitRepository
│   │   ├── Application/
│   │   │   ├── Abstractions/        # IHabitUnitOfWork (save, serializable unit), IHabitQueries,
│   │   │   │                        # ConcurrencyConflictException
│   │   │   ├── Habits/Commands/     # Create/Update/SetHabitStatus command + handler
│   │   │   ├── Habits/Queries/      # GetHabit, ListOwnHabits, ListTeamHabits query + handler
│   │   │   ├── Habits/Models/       # HabitModel, TeamHabitModel, HabitListFilter, HabitCaller
│   │   │   ├── Habits/HabitAccessFailures.cs   # domain access → 403 / 404
│   │   │   ├── IntegrationEvents/   # event data records + mapper
│   │   │   ├── Validation/          # HabitFieldRules
│   │   │   └── HabitLog.cs, ApplicationSetup.cs
│   │   ├── Infrastructure/  # HabitDbContext (+ outbox mapping), Configurations/, Migrations/,
│   │   │                    # HabitRepository, HabitQueries (LINQ), HabitUnitOfWork (domain events →
│   │   │                    # outbox, serializable unit with retry)
│   │   └── Api/             # HabitEndpoints; Habits/ (OwnHabitEndpoints, TeamHabitEndpoints);
│   │                        # Habits/Contracts/ (requests, HabitResponse, TeamHabitResponse); ApiResults
│   └── TeamPulse.Habit.Tests/
│       ├── Unit/            # aggregate, value objects, HabitAccess, field rules
│       ├── Integration/     # HabitFactory, HabitEndpointTests, CompleteHabitTests,
│       │                    # TeamHabitsTests, HabitAccessMatrixTests, OutboxTests (outage,
│       │                    # restart, two publishers), HabitEventContractTests,
│       │                    # ActivityTypeListTests, EndpointEnumerationTests, LogPrivacyTests
│       └── ConformanceTests.cs, HealthTests.cs
└── services/tracking/
    ├── TeamPulse.Tracking.Api/
    │   ├── Program.cs
    │   ├── Domain/
    │   │   ├── Common/      # AggregateRoot, IDomainEvent, DomainException, DomainRule
    │   │   └── Entries/     # ActivityEntry aggregate (owner, active and window rules), TrackedHabit,
    │   │                    # EntryStatus, ActivityType, LoggingWindow, Events/, IActivityEntryRepository
    │   ├── Application/
    │   │   ├── Abstractions/        # ITrackingUnitOfWork, IEntryQueries, IHabitLookup +
    │   │   │                        # HabitLookupResult, Duplicate/ConcurrencyConflict exceptions
    │   │   ├── Entries/Commands/    # LogActivity command + handler (retry once on a lost race)
    │   │   ├── Entries/Queries/     # ListEntries query + handler
    │   │   ├── Entries/Models/      # ActivityEntryModel, LoggedEntry, EntryListFilter, TrackingCaller
    │   │   ├── IntegrationEvents/   # ActivityLogged data + mapper
    │   │   ├── Validation/          # TrackingFieldRules
    │   │   └── TrackingLog.cs, ApplicationSetup.cs
    │   ├── Infrastructure/  # TrackingDbContext (+ outbox), Configurations/, Migrations/, repository,
    │   │                    # EntryQueries (LINQ), unit of work, Habits/HabitClient, HabitApiOptions
    │   └── Api/             # TrackingEndpoints; Entries/EntryEndpoints;
    │                        # Entries/Contracts/ (LogActivityRequest, ActivityEntryResponse); ApiResults
    └── TeamPulse.Tracking.Tests/
        ├── Unit/            # aggregate, LoggingWindow, field rules
        ├── Integration/     # TrackingFactory, FakeHabitApi, LogActivityTests, ListEntriesTests,
        │                    # EntryPrivacyTests, HabitLookupTests (403/404/409/503, forwarded
        │                    # token), ActivityLoggedEventTests (contract, timing, bus outage),
        │                    # ActivityTypeListTests, EndpointEnumerationTests, LogPrivacyTests
        └── ConformanceTests.cs, HealthTests.cs

frontend/
├── web/
│   ├── package.json                      # generate: + habit.d.ts, tracking.d.ts
│   ├── src/lib/
│   │   ├── api/client.ts                 # + habitApi, trackingApi, ApiProblem.isUnavailable
│   │   ├── activity-types.ts             # labels: Record<ActivityType, string>
│   │   ├── dates.ts                      # localToday, loggableDays
│   │   ├── url-filters.ts                # read and write filter state ↔ URL query
│   │   └── navigation.ts                 # + Habits for every role
│   ├── src/routes/(app)/
│   │   ├── +page.svelte                  # dashboard: Today + progress ring
│   │   └── habits/{+page.svelte,new/+page.svelte,[habitId]/+page.svelte,
│   │              team/+page.svelte,history/+page.svelte}
│   └── src/tests/                        # dates, filters, history join, dashboard, retry
└── ui-components/
    ├── src/components/tp-status-badge/   # NEW + spec
    ├── src/components/tp-habit-card/     # NEW + spec
    ├── src/tokens/tokens.css             # + --tp-color-status-* tokens
    └── src/index.html                    # preview entries

infra/local/
├── event-dispatcher/src/{recent-events.ts,server.ts}   # GET /_local/events ring buffer (R17)
└── smoke/src/
    ├── registry.ts                       # + habits (in `all`), habits-load (named only)
    └── checks/{habits.ts,habits-load.ts}

compose.yaml                              # habit, tracking: database, Events__*, AWS_REGION,
                                          # HabitApi__BaseUrl; depend on postgres
.env.example                              # new settings documented
README.md                                 # habits section, walkthrough steps, event inspection
docs/architecture/system-design.md        # D20, sections 4.4, 7, 8, 9.1 (done in Phase 1)
CLAUDE.md                                 # new pin, migration commands for habit and tracking,
                                          # smoke checks, repository status
```

**Structure Decision**: the layout follows system design section 10.
- **Habit and Event Tracking:** domain models (D16). Each is one project with `Domain/`,
  `Application/`, `Infrastructure/` and `Api/` folders, like Identity. Domain code references only
  the base class library, so each service keeps its own small `DomainException` and `DomainRule`.
- **Shared plumbing:**
  - Handler results and their HTTP mapping move to `TeamPulse.BuildingBlocks` (R2).
  - The outbox goes in `TeamPulse.BuildingBlocks.Persistence` beside the database initializer
    it shares a transaction with (D20).
  - Test fixtures go in `TeamPulse.BuildingBlocks.Testing`.
- **Rule logic:** transitions, access, the window and backoff are plain unit tests with no host and
  no database. Everything Postgres-specific is tested against Postgres.
- **App:** each habit page owns its state as runes. The URL is the source of truth for filters, so
  there's no shared store.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| Outbox publisher with `FOR UPDATE SKIP LOCKED`, an after-commit signal and capped backoff (R4) | FR-022 and FR-023: never lose an event, never block the member, and stay correct with two ECS tasks. SC-004 and SC-005 set the timing | Publishing right after commit loses events when the process dies (D10). A plain poll without row locks lets two tasks send every row twice. A poll without the signal adds up to a poll interval of latency to every event |
| Per-owner advisory lock when creating a habit (R7) | FR-008 says "at most 50 active habits". Two simultaneous creates must not make 51 | A count check without a lock passes for both requests. A database constraint can't count rows |
| `xmin` concurrency tokens on `habits` and `activity_entries` (R7, R9) | A concurrent complete and archive, or two tabs logging one day, must end in one consistent state and one event per real change | Last write wins could publish an event for a change that was then overwritten, or lose `previousStatus` |
| One retry of `LogActivity` on a unique or concurrency conflict (R9) | The spec's edge case: two simultaneous first logs of one day end with exactly one entry, without an error for the member | Returning `409` to a member who did nothing wrong. A raw upsert bypasses the aggregate's no-op and event rules |
| Dispatcher `GET /_local/events` (R17) | FR-038 needs an automated proof that the bus received each event intact. The dispatcher's logs don't reach Loki | Shipping the dispatcher's logs over OTLP adds a dependency and still means parsing logs. Reading the outbox tables proves only the service's own view and needs its database password in the smoke volume |
| `ContractSchema.LoadEventSchema` (R6) | FR-026: every published event must match its committed schema in tests | A JSON Schema validator package is a new dependency for what the existing checker does once the schema is wrapped in an OpenAPI 3.1 document |
| A tolerant server-side logging window, `utcToday − 8` to `utcToday + 1` (R12) | FR-015: every time zone's "today and the previous 7 days" must be accepted with no time zone stored | A per-user time zone needs an Identity change and a settings page. A strict UTC window refuses some members' "today" for part of each day |
