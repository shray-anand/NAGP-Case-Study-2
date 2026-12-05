# Implementation Plan: Insights and the Manager View

**Branch**: `006-insights-manager-view` | **Date**: 2026-12-04 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/006-insights-manager-view/spec.md`

## Summary

This slice gives the Insight service its first real code and adds the third event consumer,
`analytics-aggregator`. Logged days become each member's own analytics and their team's aggregates,
and managers get a team view that never shows a person.

| Part | What it delivers |
|---|---|
| **Insight service** | A query model (D16) without `Domain/`: two operations, `getMyAnalytics` (keyed by `sub` only) and `getTeamAnalytics` (members, the team's managers, administrators), over two DynamoDB stores through `TeamPulse.BuildingBlocks.DynamoDb`. No Postgres, no outbox (research R2, R8, R9) |
| **Stores** | The two tables section 3 already lists: `insight-user-daily` (habit runs, habit day statuses, member days, the aggregator's processed-event records) and `insight-team-daily` (team buckets per day and activity type, with contributor sets that never leave the service). Kept 400 days (R3, R10) |
| **Analytics aggregator** | A Node Lambda in Insight's boundary, on slice 5's shared module with no change to it. It consumes `ActivityLogged`, `StreakUpdated` and `HabitCompleted` and publishes nothing. A per-habit version guard, slice 5's newer-than rule and `ADD` counters give exact figures in any order, writing both tables in one transaction (R4) |
| **Privacy policy** | `TeamAggregatePolicy`, the one class that builds team figures: buckets withheld below 3 contributors (an empty bucket too), combined figures only from shown buckets, so nothing withheld can be recovered by subtraction (new decision **D25**, R7). `TeamAccess` decides who reads which team (R8) |
| **Rules, written once** | `backend/services/insight/analytics-rules/` (runs, the streak trend, member-day deltas, completion rates, policy cases). The aggregator tests the writing side, the service the reading side (R5, R6) |
| **App** | `/analytics` (own figures, then "Your team") and `/manager` ("Team view", managers and administrators, with a team picker for administrators), URL-mirrored activity type and range filters, role navigation. New library component `tp-trend-chart` with trend tokens (R13, R14) |
| **Pipeline** | Three routing rules, the function's registration and its dead-letter queue. No change to the dispatcher's delivery code, which slice 8 changes in parallel (R11) |
| **Verification** | Policy unit tests with a subtraction property test, rule cases, the aggregator's property test with 100+ shuffled orderings, DynamoDB Local integration tests, the privacy matrix, contract tests, the `insights` smoke check (in `all`) and `insights-load` (named only) (R15) |

## Technical Context

**Language/Version**: as slice 6 (C# 14 on .NET 10, TypeScript 6 on Node.js 26 with type
stripping, Svelte 5 with SvelteKit 3, Stencil 4.45). No new language.

**Primary Dependencies**: no new pins (research R1). Insight uses `TeamPulse.BuildingBlocks` and
`TeamPulse.BuildingBlocks.DynamoDb` (`AWSSDK.DynamoDBv2` 4.0.110.3). `analytics-aggregator` uses the
`@aws-sdk/*` 3.1169.0 clients through `@teampulse/lambda-shared`. The tests use `testcontainers`
12.2.1 and the Testcontainers 4.16.0 DynamoDB fixture. The trend chart is hand-written SVG.

**Storage**:
- **`insight-user-daily` (DynamoDB, owned by Insight):** `HabitRuns`, `HabitDayStatus`, `MemberDay`
  and the aggregator's `ProcessedEvent` records; keys `pk` and `sk`, TTL `expiresAt` ([data
  model](data-model.md) sections 1 to 4).
- **`insight-team-daily` (DynamoDB, owned by Insight):** `TeamBucket` (section 5).
- Both are created locally by the dispatcher from `infra/local/dynamodb/tables.json`, and by the CDK
  in slice 9.
- **`analytics-aggregator-dlq` (SQS, ElasticMQ locally):** in `infra/local/elasticmq/elasticmq.conf`.
- No relational store: Insight has no database (system design section 3).

**Testing**:
- **Insight (xUnit v3):**
  - **Unit:** `TeamAggregatePolicy` (thresholds, combination, a subtraction property test),
    `TeamAccess`, `StreakTrend` and completion rates against the shared cases, the range rules.
  - **Integration:** the DynamoDB Local fixture with items in the data model's formats. Both
    operations, validation, `503`, endpoint enumeration, the privacy matrix (FR-031), contract tests
    and the log scan.
- **Analytics aggregator (`node --test`):** the shared cases, the property test (SC-003), DynamoDB
  Local integration (two tables in one transaction, redelivery, concurrent team members, stale
  changes, dead-lettering, nothing published).
- **Dispatcher:** the new rules and the registered function. Its delivery tests unchanged.
- **Library:** `@stencil/vitest` for `tp-trend-chart`, the contrast test for the new tokens.
- **App:** Vitest for filters and URL, series mapping, navigation, the `/manager` guard, the team
  picker, unavailable and forbidden states.
- **Stack:** `insights` (in `all`) and `insights-load` (named only).

**Target Platform**: as slice 6. Insight's image keeps slice 2's shape, plus the DynamoDB library.
The aggregator runs inside the dispatcher locally, and as a `nodejs26.x` Lambda in AWS (slice 9).

**Project Type**: a web service's first business code, one new Node Lambda, local infrastructure
changes and the static SPA, inside the existing monorepo.

**Performance Goals**:
- Own analytics include a logged day within 5 s in 95% of cases with 10 members logging at once
  locally (SC-001).
- A team bucket shown within 5 s of its third contributor's log (SC-002).
- A 90-day view, own or team, within 1 s at p95, and the view following each filter change within
  1 s (SC-008).
- DynamoDB Local's 8–16 writes a second set the local figures. The aggregator adds 1 write per
  `ActivityLogged` and 1 per non-stale `StreakUpdated` (R12).

**Constraints**:
- **Privacy:**
  - No operation takes a user identifier or returns one. Own analytics are keyed by `sub`.
  - Team figures only through `TeamAggregatePolicy`: withheld below 3 contributors, combined only
    from shown buckets. The contract makes a shown figure carry `contributors >= 3` and a withheld
    one carry only `null`s.
  - Contributor sets are read only to count unions, never returned.
  - Logs carry IDs only: no activity type, status, entry date or figure (FR-032).
- **Ownership:** only `analytics-aggregator` writes the two tables. The service only reads them.
  Neither calls another service or reads another store (D9).
- **Parallel slice 8:** the dispatcher's delivery, retry, dead-letter and scheduling code is not
  touched. Every shared file gets added entries only (R11).
- **Parity:** the same endpoint and credential pattern as slices 5 and 6. `UserDaily__ServiceUrl`
  and `TeamDaily__ServiceUrl` locally, the task role in AWS.
- **Memory:** Insight within 192 MB like the other services. The dispatcher stays at 192 MB unless
  measurement says otherwise.
- **Configuration:** environment only ([data model](data-model.md) section 13). No new secrets.

**Scale/Scope**:
- 2 HTTP operations. 0 new event types, 3 routing rules.
- 2 DynamoDB tables with 4 item kinds and the processed-event record, 1 dead-letter queue.
- 1 new Node workspace. No new .NET library.
- 1 new library component. 2 new routes and 2 navigation links.
- 2 smoke checks.
- Hundreds of members, teams of up to a few dozen, 5 activity types, ranges of at most 90 days.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | **Individual data:** own analytics are keyed by the token's `sub`, and no operation takes a user identifier (FR-001). **Managers and admins:** get only team figures, through `getTeamAnalytics`; a manager gets their own analytics like anyone and nobody else's (FR-031). **Minimum group size:** buckets withheld below 3 distinct contributors, including empty ones, for every reader. Combined figures only from shown buckets, so subtraction recovers nothing (FR-010, FR-014, D25). The rule is one class, `TeamAggregatePolicy`, applied server-side. **Storage:** team reads touch only `insight-team-daily`, which holds no member figures (R3). **Events:** unchanged; the aggregator publishes none. **Logs:** IDs only, scanned in tests and in Loki |
| **II. Service Autonomy** | PASS | No new service. Insight owns `insight-user-daily` and `insight-team-daily`. `analytics-aggregator` belongs to Insight's boundary and touches only those tables and its own dead-letter queue (D9). It reads no other store and calls no service. Insight never calls Identity: claims carry role, team and managed team. The app gets team names from Identity's existing public list |
| **III. Contract-First** | PASS | `insight.yaml` (two operations) is committed in this phase, before any code, and Insight's conformance test lists both in `PendingOperationIds` so the branch stays green. No event schema changes. The routing rules land with the function's registration, because the dispatcher refuses unregistered targets (R11). Contract tests cover both operations |
| **IV. Event-Driven Processing** | PASS | Every figure is computed by the asynchronous consumer, never in a log or completion request (FR-015). The service reads projections: counts as stored, the streak trend read off the runs the consumer maintains (R5). The consumer is idempotent: processed-event records commit with each change, empty results commit nothing (slice 6's R12). Any delivery order gives the same result (SC-003). Analytics live in DynamoDB |
| **V. Local–Cloud Parity** | PASS | One `docker compose up` runs everything. The dispatcher hosts the new function, creates both tables and routes the three rules. ElasticMQ holds its dead-letter queue. Only endpoints and placeholder keys differ, through configuration |
| **VI. Secure by Default** | PASS | No new secrets. Every operation needs a session. Team access is checked server-side on every request from the validated claims, and proved by endpoint enumeration and the privacy matrix. Least privilege in AWS (slice 9, system design 9.2): Insight's task role reads `insight-*`; the aggregator's role gets its two tables and `sqs:SendMessage` on its own queue, and no `events:PutEvents`, because it publishes nothing. No Lambda in the VPC |
| **VII. Observable Services** | PASS | Structured logs from the service and the aggregator, the aggregator's exported to Loki through the dispatcher. The correlation ID and `traceparent` flow from the log request through the events to the aggregator (FR-033). Countable events: `team_analytics_read`, `team_analytics_refused`, `analytics_read_failed`, `event_processed` (with `outcome`), and slice 5's delivery and dead-letter events |
| **Platform constraints** | PASS | Insight is .NET and ASP.NET Core as a query model. The consumer is a Node.js Lambda. The app uses Svelte 5 runes and stays a static build. The trend chart is a Stencil component with library tokens |
| **Quality gates** | PASS (planned) | **Unit:** the aggregation rules (runs, deltas, rates, the minimum group policy), as the constitution requires. **Contract:** two operations. **Authorization:** the privacy matrix (a manager token gets no individual's analytics and no other team; employees only their own team; no figure below 3). **Compose end to end:** `insights`. **Docs:** README analytics section, walkthrough, `insight.yaml` |

Nothing violates the constitution. The pieces beyond the simplest design are justified under
Complexity Tracking.

**Re-check after Phase 1:** PASS.
- **Data model:** every member item's key starts from the owner's `sub`. Team buckets carry
  contributor IDs only to count them, and no read model or contract field exposes them. No other
  service's data.
- **Contracts:** no operation takes a user identifier. `ShownFigure` requires `contributors >= 3`;
  `WithheldFigure` allows only `null`. No event changes.
- **No new service, store type, library or language.**
- **System design:** one decision added and three sections updated, all in this phase:
  - **D25:** fixed daily buckets per activity type; combined figures only from shown buckets.
  - **Section 3.1:** Insight's row, and the layout rule for query models (no `Domain/`).
  - **Section 5:** the team aggregates row.
  - **Section 8:** `/analytics` and `/manager`.
- **Spec:** consistent. One detail is pinned here that the spec leaves open: an empty bucket is
  withheld exactly like one with 1 or 2 contributors (R7), which FR-010's "fewer than 3" already
  covers.

## Project Structure

### Documentation (this feature)

```text
specs/006-insights-manager-view/
├── spec.md
├── plan.md               # this file
├── research.md           # Phase 0
├── data-model.md         # Phase 1
├── quickstart.md         # Phase 1
├── contracts/            # Phase 1: index + slice-specific interfaces
│   ├── README.md
│   ├── ui-components.md
│   └── web-routes.md
├── checklists/requirements.md
└── tasks.md              # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

The tree shows only what this slice adds or changes. Everything else is as slice 6 left it.

```text
contracts/
├── openapi/insight.yaml                  # CHANGED: two operations (Phase 1, done)
└── events/routing.json                   # CHANGED: three rules, with the aggregator's registration

package.json                              # workspaces + backend/lambdas/analytics-aggregator

backend/
├── services/insight/
│   ├── analytics-rules/{README.md,cases.json}    # NEW: written once (R5, R6, R7)
│   ├── Dockerfile                        # + TeamPulse.BuildingBlocks.DynamoDb
│   ├── TeamPulse.Insight.Api/
│   │   ├── Application/
│   │   │   ├── Abstractions/             # IMemberAnalyticsQueries, ITeamAnalyticsQueries,
│   │   │   │                             # AnalyticsStoreUnavailableException
│   │   │   ├── MemberAnalytics/{Queries,Models}/   # GetMyAnalytics; StreakTrend
│   │   │   ├── TeamAnalytics/{Queries,Models}/     # GetTeamAnalytics
│   │   │   ├── Privacy/                  # TeamAggregatePolicy, TeamAccess
│   │   │   ├── Validation/               # AnalyticsRangeRules (today, from, to)
│   │   │   ├── ApplicationSetup.cs
│   │   │   └── InsightLog.cs
│   │   ├── Infrastructure/
│   │   │   ├── Stores/                   # UserDailyStore, TeamDailyStore (markers),
│   │   │   │                             # DynamoMemberAnalyticsQueries, DynamoTeamAnalyticsQueries
│   │   │   └── InfrastructureSetup.cs    # AddTeamPulseDynamoStore × 2
│   │   ├── Api/                          # MemberAnalytics/, TeamAnalytics/, each with Contracts/
│   │   ├── Program.cs                    # + application, infrastructure, endpoints
│   │   └── TeamPulse.Insight.Api.csproj  # + DynamoDb library
│   └── TeamPulse.Insight.Tests/
│       ├── Unit/                         # TeamAggregatePolicyTests (+ subtraction property),
│       │                                 # TeamAccessTests, StreakTrendTests, AnalyticsRangeRulesTests
│       ├── Integration/                  # operations, PrivacyMatrixTests, StoreOutageTests,
│       │                                 # EndpointEnumerationTests, LogPrivacyTests,
│       │                                 # ActivityTypeListTests, contract shapes
│       └── ConformanceTests.cs           # PendingOperationIds (Phase 1, done) shrinks to empty
└── lambdas/analytics-aggregator/         # NEW: @teampulse/analytics-aggregator
    ├── package.json
    ├── src/{handler,projection,store}.ts
    └── test/                             # cases, property, DynamoDB Local integration

frontend/
├── ui-components/
│   ├── src/components/tp-trend-chart/    # NEW + spec
│   ├── src/tokens/{tokens.css,contrast.test.ts}   # + trend tokens
│   └── src/index.html                    # preview
└── web/
    ├── package.json                      # generate: + insight.yaml
    └── src/
        ├── lib/api/client.ts             # + insightApi
        ├── lib/analytics.ts              # NEW: series mapping
        ├── lib/url-filters.ts            # + analytics filters
        ├── lib/navigation.ts             # + Analytics, Team view
        ├── routes/(app)/analytics/+page.svelte
        ├── routes/(app)/manager/{+layout.ts,+page.svelte}
        └── tests/                        # filters, mapping, guard, picker, states

infra/local/
├── event-dispatcher/
│   ├── Dockerfile                        # + analytics-aggregator workspace
│   ├── package.json                      # + @teampulse/analytics-aggregator
│   ├── src/functions.ts                  # + analytics-aggregator (registry entry only)
│   └── test/                             # rules and registration
├── dynamodb/tables.json                  # + insight-user-daily, insight-team-daily
├── elasticmq/elasticmq.conf              # + analytics-aggregator-dlq
└── smoke/src/
    ├── registry.ts                       # + insights (in `all`), insights-load (named only)
    ├── insight-client.ts                 # NEW
    └── checks/{insights.ts,insights-load.ts}   # NEW

compose.yaml                              # insight: AWS_REGION, UserDaily__*, TeamDaily__*;
                                          # dispatcher: ANALYTICS_AGGREGATOR_* settings
.env.example                              # INSIGHTS_LOAD_MEMBERS
README.md                                 # analytics, team view, walkthrough
docs/architecture/system-design.md        # D25, sections 3.1, 5, 8 (Phase 1, done)
CLAUDE.md                                 # status, workspaces, smoke checks, Insight's layout
```

**Structure Decision**: the layout follows system design section 10 and slice 6's precedents.
- **Insight** is a query model (D16): `Application/`, `Infrastructure/` and `Api/` without `Domain/`
  (section 3.1, updated). Its privacy rules are plain classes in `Application/Privacy/`. DynamoDB
  reads sit behind two ports, one per table, like Challenge's `IProgressQueries`.
- **Rules that both sides follow** (runs, the trend, rates, the policy cases) sit with the Insight
  service that owns them, as the streak rules sit with Tracking and the scoring rules with
  Challenge.
- **The aggregator** is one workspace in `backend/lambdas/`, importing the shared module by package
  name.
- **Local-only behaviour** stays in the dispatcher (function hosting, table bootstrap), and this
  slice only registers things there.
- **App:** each page owns its state as runes. Fetching and series mapping are plain functions in
  `#lib/analytics.ts`.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| Combined team figures only from shown buckets, with contributor sets for exact unions (D25, R7) | FR-014 and the clarification: no withheld bucket may be recoverable by subtraction, and combined figures carry their distinct contributor count | Checking each figure on its own lets the all-types figure minus the shown types, or two overlapping ranges, reveal a withheld bucket. Counters can't count a member once across days |
| Two tables instead of one (R3) | The team read path touches only a table without member figures, as section 3 already plans | One table separates individual and team data only by key prefixes in read code |
| Per-habit run intervals and day status items (R5) | FR-004's trend must be exact for every day, including after a backfill joins two runs | Trend points from `StreakUpdated` carry no date and leave stale values; per-day stored values rewrite a whole run per backfill; a day map per habit costs about 70 write units per log in AWS |
| A per-habit version guard and day statuses (R4) | SC-003: the same figures in any delivery order, with corrections | Counting from `previousStatus` depends on delivery order |
| An empty bucket is withheld like a small one (R7) | In a team of 3, "0 contributors" tells each member that the other two didn't log | Showing zeros reveals each person's absence in small teams |
