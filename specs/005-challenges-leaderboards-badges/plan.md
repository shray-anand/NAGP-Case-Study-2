# Implementation Plan: Challenges, Leaderboards and Badges

**Branch**: `005-challenges-leaderboards-badges` | **Date**: 2026-12-02 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/005-challenges-leaderboards-badges/spec.md`

## Summary

This slice gives the Challenge service its first domain code and adds the second event consumer,
`challenge-processor`. Administrators create time-boxed challenges. Members join them. Logged days
become personal progress, team standings and badges.

| Part | What it delivers |
|---|---|
| **Challenge service** | The domain-model layout (D16) over the `challenge` database: `Challenge` and `Enrollment` aggregates, eight operations, the outbox for `ChallengeJoined`. Creating and deleting need the admin role. A unique index makes a repeat join a no-op, and an `ON DELETE RESTRICT` foreign key makes a delete and a first join exclusive. Every date rule uses the caller's `today` (research R2 to R4) |
| **Progress store** | One DynamoDB table, `challenge-progress` (new decision **D23**), holding the member lock, recent day statuses (10-day TTL), member progress with the enrollment copy (D14), team standings, badge awards and processed-event records (R5) |
| **Challenge processor** | A Node Lambda in Challenge's boundary, on slice 5's shared module. It consumes `ChallengeJoined`, `ActivityLogged`, `StreakUpdated` and `HabitCompleted`, and publishes `ChallengeProgressUpdated` and `BadgeAwarded`. A member lock serialises one member's events, and version-checked standings give exact event values (R6, R14) |
| **Rules, written once** | `backend/services/challenge/scoring-rules/` (counting window, counted days, capped team percent) and `badge-rules/` (`badges.json` catalog with five badges, and its cases). The processor is tested against both. The service serves the catalog's text from the same file (R7, R8) |
| **Leaderboard** | A pure domain policy in the service: suppression below 3 participants for every reader, competition ranking by percent complete, and `live`, `provisional` or `final` results (R9) |
| **Shared plumbing** | `TeamPulse.BuildingBlocks.DynamoDb` (new decision **D24**): store options, the client with placeholder credentials locally, the warm-up read and failure classification. Tracking moves onto it unchanged (R13). The consumer module stops writing a processed record for results that change nothing (R12) |
| **App** | `/challenges` with URL-mirrored filters, `/challenges/[challengeId]` with join, own progress and leaderboard, `/challenges/badges`, `/admin/challenges`, and a dashboard section. New library components `tp-leaderboard`, `tp-progress-card` and `tp-badge` with tokens. Progress is re-read once a second for up to 10 s after a log or join (R15) |
| **Verification** | Domain unit tests, scoring and badge cases, a property test with 100+ shuffled orderings with repeats, DynamoDB Local and Postgres integration tests, the join/delete race, the privacy matrix, contract tests, the `challenges` smoke check (in `all`) and `challenges-load` (named only) (R16) |

## Technical Context

**Language/Version**: as slice 5 (C# 14 on .NET 10, TypeScript 6 on Node.js 26 with type
stripping, Svelte 5 with SvelteKit 3, Stencil 4.45). No new language.

**Primary Dependencies**: no new pins (research R1). Challenge uses EF Core 10.0.15, Npgsql 10.0.3,
`AWSSDK.EventBridge` and `AWSSDK.DynamoDBv2`. `challenge-processor` uses the `@aws-sdk/*` 3.1169.0
clients through `@teampulse/lambda-shared`. The tests use `testcontainers` 12.2.1 and the
Testcontainers 4.16.0 fixtures.

**Storage**:
- **`challenge` (Postgres, owned by Challenge):** `challenges`, `enrollments` and
  `outbox_messages`, through EF Core migrations applied at startup ([data model](data-model.md)
  sections 1 to 3). The database, its user and secret exist since slice 2.
- **`challenge-progress` (DynamoDB, owned by Challenge):** six item kinds in one table, keys `pk`
  and `sk`, TTL `expiresAt` (data model sections 4 to 9). Created locally by the dispatcher from
  `infra/local/dynamodb/tables.json`, and by the CDK in slice 9.
- **`challenge-processor-dlq` (SQS, ElasticMQ locally):** in `infra/local/elasticmq/elasticmq.conf`.

**Testing**:
- **Challenge (xUnit v3):**
  - **Unit:** the aggregates, the leaderboard policy, the field rules, the badge catalog file.
  - **Integration:** Postgres and DynamoDB Local fixtures. Every operation, the join/delete race,
    the outbox, `503`, endpoint enumeration, the privacy matrix (FR-031), contract tests and the
    log scan.
- **Lambdas (`node --test`):**
  - **Shared module:** the empty-result change.
  - **Challenge processor:** scoring and badge cases, the property test (SC-003), DynamoDB Local
    integration (redelivery, concurrency, crash before publish, transaction size, schemas).
  - **Streak processor:** its stale-event test adjusted.
- **Dispatcher:** the new rules and the registered function.
- **App:** Vitest for filters, `watchProgress`, the join, create and delete flows and the
  unavailable states. `@stencil/vitest` for the three components. The contrast test.
- **Stack:** `challenges` (in `all`) and `challenges-load` (named only).

**Target Platform**: as slice 5. Challenge's image keeps slice 2's shape. The processor runs inside
the dispatcher locally, and as a `nodejs26.x` Lambda in AWS (slice 9).

**Project Type**: a web service's first domain code, one new Node Lambda, one new .NET library, a
change to the shared consumer module, local infrastructure changes and the static SPA, inside the
existing monorepo.

**Performance Goals**:
- Own progress and the team standing visible in the app within 5 s of a log, in 95% of cases, with
  10 members logging at once locally (SC-001).
- A badge visible within 5 s, in 95% of cases (SC-002).
- Every `ChallengeProgressUpdated` on the bus within 10 s of its `ActivityLogged` in
  `challenges-load`.
- The challenge list follows a filter change within 1 s with 100 challenges (SC-008).
- DynamoDB Local's 8–16 writes a second set the local figures (slice 5's R17). This slice keeps the
  added writes to about 2 per logged day (R12, R14).

**Constraints**:
- **Privacy:**
  - No operation takes a user identifier or returns one. `joined`, progress and badges are the
    caller's own, keyed by `sub`.
  - The leaderboard is team-level, with suppression below 3 participants applied by the service
    for every caller (FR-016).
  - Events and logs carry IDs, dates and counts only: no challenge, habit or badge text (FR-032).
- **Ownership:** only `challenge-processor` writes `challenge-progress`. The service only reads
  progress, standings and badges. Neither calls another service. The processor never reads
  Postgres (D9, D14).
- **Parity:** the same endpoint and credential pattern as slice 5. `Progress__ServiceUrl` locally,
  the task role in AWS. The processor gets EventBridge-shaped events in both.
- **Memory:** Challenge within 192 MB, like Habit and Tracking. The dispatcher stays at 192 MB
  unless measurement in tasks says otherwise.
- **Configuration:** environment only (data model section 17). No new secrets.

**Scale/Scope**:
- 8 HTTP operations. 3 new event types and 4 routing rules.
- 2 Postgres tables, 1 DynamoDB table with 6 item kinds, 1 dead-letter queue.
- 1 new Node workspace and 1 new .NET library.
- 3 new library components. 4 new routes and a dashboard section.
- 2 smoke checks.
- Hundreds of members, a handful of concurrent challenges, at most 90 days each.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | **Individual data:** progress, enrollment and badges are readable only by their owner. Keys come from the token's `sub`, and no operation takes a user identifier (FR-020). **Aggregates:** the leaderboard is team-level only. A team with fewer than 3 participants shows no figures to anyone, including its own members, so nobody can subtract their own progress to learn a teammate's (FR-016, R9). No operation lists who joined (FR-017). Managers and administrators get exactly what members get. **Events:** IDs, dates and counts. `ChallengeProgressUpdated` carries `participants`, so slice 8 can apply the same threshold (R10). **Logs:** no names, activity types or per-person figures (data model section 16), scanned in tests and in Loki |
| **II. Service Autonomy** | PASS | No new service. Challenge owns `challenge` (Postgres) and `challenge-progress` (DynamoDB). `challenge-processor` belongs to Challenge's boundary, touches only its table and its dead-letter queue, and keeps its own enrollment copy instead of reading Postgres (D9, D14). Team names come to the app from Identity's existing public list; Challenge never calls Identity. The new .NET library and the module change are plumbing with no domain types (D17, D18) |
| **III. Contract-First** | PASS | `challenge.yaml` (eight operations) and the three event schemas are committed in this phase, before any code. Challenge's conformance test lists the not-yet-built operations in `PendingOperationIds` so the branch stays green. The routing rules land with the processor's registration, because the dispatcher refuses unregistered targets (R11). Contract tests cover every operation and every published event |
| **IV. Event-Driven Processing** | PASS | Progress, standings and badges are computed only by the asynchronous consumer, never in a join or log request (FR-010). Joining persists first, then publishes through the outbox. The consumer is idempotent: processed-event records commit with each change. Results that change nothing write nothing and stay idempotent because state only moves forward (R12). Any delivery order gives the same result (SC-003). Derived data is in DynamoDB, transactional data in Postgres |
| **V. Local–Cloud Parity** | PASS | One `docker compose up` runs everything. The dispatcher hosts the new function, creates its table and routes the four rules. ElasticMQ holds its dead-letter queue. Only endpoints and placeholder keys differ, through configuration |
| **VI. Secure by Default** | PASS | No new secrets: `challenge_svc`'s password has come from `secrets-init` since slice 2. Every operation needs a session; create and delete need the admin role, enforced server-side and proved by endpoint enumeration and the privacy matrix. Least privilege in AWS (slice 9, system design 9.2 updated): Challenge's task role gets `events:PutEvents` and read on `challenge-progress`; the processor's role gets its table, `events:PutEvents` and `sqs:SendMessage` on its own queue. No Lambda in the VPC |
| **VII. Observable Services** | PASS | Structured logs from the service and the processor, the processor's exported to Loki through the dispatcher. The correlation ID and `traceparent` flow from the join or log request through the outbox, the processor and its events (FR-033). Countable events: `challenge_joined`, `challenge_join_refused`, `progress_read_failed`, `event_processed` (with `outcome`), `standing_updated`, `badge_awarded`, and slice 5's delivery and dead-letter events |
| **Platform constraints** | PASS | Challenge is .NET and ASP.NET Core in the domain-model layout. The consumer is a Node.js Lambda. The app uses Svelte 5 runes and stays a static build. The leaderboard table, progress card and badge are Stencil components with library tokens, and the progress ring is the library's |
| **Quality gates** | PASS (planned) | **Unit:** badge rules, scoring and leaderboard aggregation, as the constitution requires. **Contract:** eight operations and three events. **Authorization:** the privacy matrix (a manager token gets nobody's progress; members and managers can't create or delete; suppression for every role). **Compose end to end:** `challenges`. **Docs:** README challenges section, walkthrough, `challenge.yaml` |

Nothing violates the constitution. The pieces beyond the simplest design are justified under
Complexity Tracking.

**Re-check after Phase 1:** PASS.
- **Data model:** every member item's key starts from the owner's `sub`. Standings carry no member
  list. No other service's data.
- **Contracts:** no operation takes a user identifier; `TeamStanding` forbids extra properties and
  nulls every figure below the threshold; no event carries free text.
- **No new service, store type or language.**
- **System design:** two decisions added and five sections updated, all in this phase:
  - **D23:** Challenge's DynamoDB data in one table, `challenge-progress` (section 3's table and
    9.2's IAM row).
  - **D24:** `TeamPulse.BuildingBlocks.DynamoDb` (sections 7 and 10).
  - **Section 4.3:** `joinedOn` on `ChallengeJoined`, `participants` on
    `ChallengeProgressUpdated`, the meaning of `score`, and the consumer module's empty result.
  - **Section 5:** the leaderboard row, with the suppression.
  - **Section 8:** the challenge routes.
  - **D14:** its trade-off note is replaced: the member lock and recent day statuses mean a log at
    the moment of joining is no longer missed.
- **Spec:** aligned after `/speckit-analyze`: FR-018 and the late-logging edge case now say
  results become final from `endDate + 10` (R3); FR-006 names the join date and FR-011 the
  number of participants (R10); the day-status entity says it expires after 10 days (R7). The
  plan still pins one detail the spec leaves open: ties are judged on whole percentages (R7).

## Project Structure

### Documentation (this feature)

```text
specs/005-challenges-leaderboards-badges/
├── spec.md
├── plan.md               # this file
├── research.md           # Phase 0
├── data-model.md         # Phase 1
├── quickstart.md         # Phase 1
├── contracts/            # Phase 1: index + slice-specific interfaces
│   ├── README.md
│   ├── consumer-module.md
│   ├── ui-components.md
│   └── web-routes.md
├── checklists/requirements.md
└── tasks.md              # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

The tree shows only what this slice adds or changes. Everything else is as slice 5 left it.

```text
contracts/
├── openapi/challenge.yaml                # CHANGED: eight operations (Phase 1, done)
└── events/
    ├── challenge-joined.schema.json      # NEW (Phase 1, done)
    ├── challenge-progress-updated.schema.json   # NEW (Phase 1, done)
    ├── badge-awarded.schema.json         # NEW (Phase 1, done)
    └── routing.json                      # CHANGED: four rules, with the processor's registration

package.json                              # workspaces + backend/lambdas/challenge-processor

backend/
├── TeamPulse.slnx                        # + TeamPulse.BuildingBlocks.DynamoDb
├── building-blocks/
│   ├── TeamPulse.BuildingBlocks.DynamoDb/    # NEW (D24): DynamoStoreOptions + validator,
│   │                                         # DynamoStoreClient, DynamoStoreWarmup,
│   │                                         # DynamoStoreFailure, AddTeamPulseDynamoStore
│   └── TeamPulse.BuildingBlocks.Tests/DynamoDb/   # options, client, failure classification
├── services/tracking/TeamPulse.Tracking.Api/
│   └── Infrastructure/Streaks/           # moves onto the library; settings unchanged
├── services/challenge/
│   ├── scoring-rules/{README.md,cases.json}      # NEW: written once (R7)
│   ├── badge-rules/{README.md,badges.json,cases.json}   # NEW: the catalog (R8)
│   ├── TeamPulse.Challenge.Api/
│   │   ├── Domain/
│   │   │   ├── Common/                   # AggregateRoot, DomainException, DomainRule, Text
│   │   │   ├── Challenges/               # Challenge, ChallengeName, ChallengeDescription,
│   │   │   │                             # ChallengeWindow, ChallengeStatus, ActivityType,
│   │   │   │                             # IChallengeRepository
│   │   │   ├── Enrollments/              # Enrollment, Events/MemberJoined, IEnrollmentRepository
│   │   │   ├── Leaderboards/             # Leaderboard, StandingSnapshot, LeaderboardResults
│   │   │   └── Badges/                   # BadgeCatalog (reads the embedded badges.json)
│   │   ├── Application/
│   │   │   ├── Abstractions/             # IChallengeUnitOfWork, IChallengeQueries,
│   │   │   │                             # IProgressQueries, ProgressStoreUnavailableException
│   │   │   ├── Challenges/{Commands,Queries,Models}/   # Create, Delete, Get, List
│   │   │   ├── Enrollments/{Commands,Queries,Models}/  # Join, GetMyProgress
│   │   │   ├── Leaderboards/{Queries,Models}/          # GetLeaderboard
│   │   │   ├── Badges/{Queries,Models}/                # GetMyBadges
│   │   │   ├── IntegrationEvents/        # ChallengeJoinedData, mapper
│   │   │   ├── Validation/               # ChallengeFieldRules, today rule
│   │   │   └── ChallengeLog.cs
│   │   ├── Infrastructure/
│   │   │   ├── Persistence/              # ChallengeDbContext, configurations, migrations,
│   │   │   │                             # unit of work, design-time factory
│   │   │   ├── Repositories/, Queries/   # EF Core only (LINQ, ExecuteDelete)
│   │   │   └── Progress/                 # DynamoProgressQueries (keys from sub)
│   │   ├── Api/                          # Challenges/, Enrollments/, Leaderboards/, Badges/,
│   │   │                                 # each with Contracts/
│   │   └── TeamPulse.Challenge.Api.csproj    # + Persistence, DynamoDb; badges.json embedded
│   └── TeamPulse.Challenge.Tests/
│       ├── Unit/                         # ChallengeTests, EnrollmentTests, LeaderboardTests,
│       │                                 # ChallengeFieldRulesTests, BadgeCatalogTests
│       ├── Integration/                  # operations, JoinDeleteRaceTests, OutboxTests,
│       │                                 # PrivacyMatrixTests, ProgressStoreOutageTests,
│       │                                 # EndpointEnumerationTests, LogPrivacyTests,
│       │                                 # ActivityTypeListTests, contract shapes
│       └── ConformanceTests.cs           # PendingOperationIds shrinks to empty
└── lambdas/
    ├── shared/src/consumer.ts            # empty result commits nothing; outcome `unchanged`
    ├── streak-processor/test/            # stale-event test adjusted
    └── challenge-processor/              # NEW: @teampulse/challenge-processor
        ├── package.json
        ├── src/{handler,scoring,badges,progress-store}.ts
        └── test/                         # cases, property, DynamoDB Local integration, schemas

frontend/
├── ui-components/
│   ├── src/components/{tp-leaderboard,tp-progress-card,tp-badge}/   # NEW + specs
│   ├── src/tokens/{tokens.css,contrast.test.ts}   # + leaderboard and badge tokens
│   └── src/index.html                    # preview
└── web/
    ├── package.json                      # generate: + challenge.yaml
    └── src/
        ├── lib/api/client.ts             # + challengeApi
        ├── lib/challenges.ts             # NEW: watchProgress, leaderboardRows
        ├── lib/url-filters.ts            # + challenge filters
        ├── lib/navigation.ts             # + Challenges
        ├── routes/(app)/+page.svelte     # dashboard Challenges section
        ├── routes/(app)/challenges/{+page.svelte,[challengeId]/+page.svelte,badges/+page.svelte}
        ├── routes/(app)/admin/challenges/+page.svelte, admin/+page.svelte (link)
        └── tests/                        # filters, watch, join, admin, states

infra/local/
├── event-dispatcher/
│   ├── Dockerfile                        # + challenge-processor workspace, badge-rules
│   ├── package.json                      # + @teampulse/challenge-processor
│   ├── src/functions.ts                  # + challenge-processor
│   └── test/                             # rules and registration
├── dynamodb/tables.json                  # + challenge-progress
├── elasticmq/elasticmq.conf              # + challenge-processor-dlq
└── smoke/src/
    ├── registry.ts                       # + challenges (in `all`), challenges-load (named only)
    ├── challenge-client.ts               # NEW
    ├── checks/{challenges.ts,challenges-load.ts}   # NEW
    └── checks/dispatcher.ts              # sample HabitCompleted → HabitArchived (R11)

compose.yaml                              # challenge: Database__*, Events__*, Progress__*;
                                          # dispatcher: CHALLENGE_PROCESSOR_* settings
.env.example                              # CHALLENGES_LOAD_MEMBERS
README.md                                 # challenges, leaderboards, badges, walkthrough
docs/architecture/system-design.md        # D23, D24, sections 3, 4.3, 5, 7, 8, 9.2, 10, D14 (Phase 1, done)
CLAUDE.md                                 # status, commands, workspaces, smoke checks, library
```

**Structure Decision**: the layout follows system design section 10 and slice 5's precedents.
- **Challenge** gets the domain-model layout (D16). The aggregates hold the date and join rules.
  The leaderboard policy is a pure domain class. Postgres access is EF Core only; DynamoDB reads sit
  behind `IProgressQueries`, like Tracking's `IStreakQueries`.
- **Rules that both sides read** (the badge catalog) and rules only the processor applies (scoring)
  sit with the Challenge service that owns them, as the streak rules sit with Tracking.
- **The processor** is one workspace in `backend/lambdas/`, importing the shared module by package
  name.
- **Local-only behaviour** stays in the dispatcher (function hosting, table bootstrap).
- **App:** each page owns its state as runes. Fetching and watching are plain functions in
  `#lib/challenges.ts`.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| Day statuses for every member, kept 10 days (R6, R7) | FR-008 and clarification Q2: a done day on the join date counts even if logged before joining; two habits of one type on one day count once; a correction recomputes the day | Counting only events seen after the join loses the morning's entry. Counters can't tell "another habit is still done" from "nothing is done" |
| Member lock item (R6) | A member's join and a log processed at the same moment would each read the other's state before it existed, and the day would be lost | Without a shared item the two transactions touch disjoint items and both commit |
| Version-checked team standing (R14) | FR-011: one `ChallengeProgressUpdated` with the new values per change | Summing members at read time gives no exact values for the event. Sharded counters are for write rates far above this |
| One DynamoDB table instead of three (D23, R5) | The consumer module's one-table contract and one transaction with the processed record (D21). Free-tier capacity is shared across tables | Three tables need a multi-table module context, three bootstraps and three IAM grants for data always read and written together |
| A third BuildingBlocks library (D24, R13) | The second service needing DynamoDB; Insight and Notification follow | Copies of credential handling in every service; or AWS DynamoDB in Identity's and Habit's images; or EF Core in Insight's |
| Empty results commit nothing (R12) | Two consumers per logged day against DynamoDB Local's write ceiling; most `StreakUpdated` deliveries award nothing | Writing a record per event costs about 30% more writes on the load path and protects nothing, because such events are no-ops on any state |
| Foreign key with `ON DELETE RESTRICT` as the race guard (R2) | Clarification Q4: a delete and a first join must not both succeed | A serializable count-then-delete needs retry handling that slice 5 found fragile under load |
