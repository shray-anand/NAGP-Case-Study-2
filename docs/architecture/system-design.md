# TeamPulse System Design

**Status:** Accepted v1.1 · **Date:** 2026-11-24 · **Governed by:** [constitution](../../.specify/memory/constitution.md)

This document fixes the system-wide architecture before feature work starts. Feature specs and
plans under `specs/` build on it and must not contradict it. To change a decision, update the
decision log (section 12) first.

Scope comes from the [case study](../requirements/Case%20Study%202%20-%20TeamPulse.pdf). The
Recommendation service mentioned in `submission.txt` is out of scope.

## 1. Architecture at a glance

```mermaid
flowchart LR
  user(["Employee / Manager / Admin"]) -->|HTTPS| cf["CloudFront"]
  cf -->|"/*"| s3[("S3: SvelteKit static build")]
  cf -->|"/api/*"| alb["ALB (path routing)"]

  subgraph ecs["ECS Fargate (app subnets)"]
    identity["Identity"]
    habit["Habit"]
    tracking["Event Tracking"]
    challenge["Challenge"]
    insight["Insight"]
    notification["Notification"]
  end

  alb --> identity & habit & tracking & challenge & insight
  tracking -->|"validate habit (sync)"| habit

  rds[("RDS PostgreSQL: identity, habit, tracking, challenge DBs")]
  identity & habit & tracking & challenge --> rds

  bus{{"EventBridge bus: teampulse"}}
  habit & tracking & challenge -->|PutEvents| bus
  bus --> streak["λ streak-processor"]
  bus --> chproc["λ challenge-processor"]
  bus --> agg["λ analytics-aggregator"]
  bus --> queue[["SQS: notification queue"]]
  queue --> notification
  streak & chproc -->|PutEvents| bus

  ddb[("DynamoDB: streaks, progress, badges, analytics")]
  streak & chproc & agg --> ddb
  tracking & challenge & insight & notification --> ddb
```

The diagram shows the production target's edge, CloudFront (D3). The assignment deployment
has no CloudFront (D36). The ALB is the edge, and its catch-all rule sends `/*` to a small nginx
task, the site proxy, which reads the same private S3 bucket.

The design rests on four ideas:

1. **One synchronous internal call.** Event Tracking calls Habit to validate a habit. Every
   other piece of context comes from JWT claims (user, team, role) or from events.
2. **Lambdas belong to services.** Each Lambda is part of exactly one service's boundary and
   only touches that service's data (decision D9).
3. **Writes are transactional, analytics are event-driven.** Activities are written to RDS
   and published through a transactional outbox. Lambdas then derive streaks, badges,
   challenge progress and analytics into DynamoDB.
4. **Local mirrors AWS.** The same container images and the same event routing config run
   under Docker Compose and in AWS. Only configuration changes (section 9).

## 2. Domain model and roles

| Term | Meaning | Owner |
|---|---|---|
| User | An employee account with one role and one team | Identity |
| Team | A group of users. A manager is assigned to view one team's aggregates | Identity |
| Habit | A wellness goal a user creates, either `private` or `team-shared`, with an activity type (for example `exercise`, `hydration`, `sleep`, `mindfulness`). Its status is `active` or `completed` | Habit |
| Activity log entry | One occurrence (task) of a habit on a date, with status `done` or `missed` | Event Tracking |
| Streak | Consecutive days a habit was completed | Event Tracking (computed by Lambda) |
| Challenge | A time-boxed team competition on an activity type. Users join it, and their activities count toward their team's score | Challenge |
| Badge | An award for a user, granted by rules defined in Challenge's repo folder (static JSON shared by the API and the Lambda) | Challenge |
| Analytics | Per-user stats, plus per-team aggregates over time and activity type | Insight |

The submission walkthrough describes creating an "Activity" and marking it
missed / done / completed. This design maps those words as follows:
- **Create an Activity:** create a **habit**.
- **`done` / `missed`:** the status of one particular task, meaning a single activity entry,
  owned by Event Tracking.
- **`completed`:** the user marks the **whole habit** as achieved, owned by Habit. This
  publishes `HabitCompleted`.

**Roles:**
- **employee:** works with their own data. Sees their team's team-shared habits and team-level
  aggregates. Joins challenges themselves ("Employee signs in and joins a wellness challenge").
- **manager:** sees only aggregates for the team they manage. Their own personal data stays
  private to them.
- **admin:** manages users, teams and challenges through the admin views. Sees only
  aggregates.

**Teams:** each user belongs to exactly one team, chosen at registration from the teams an
admin has created. The case study doesn't go further than this, so this is the minimal model.

## 3. Services and data ownership

One RDS instance (free tier) hosts **one database per service**, each with its own
credentials. No service reads another's database (Principle II).

| Service | Responsibility | RDS database | DynamoDB tables | Lambdas it owns | Public route |
|---|---|---|---|---|---|
| Identity | Registration, login, users, teams, roles. Issues JWTs | `identity` | – | – | `/api/identity/*` |
| Habit | Private and team-shared habits | `habit` (+ outbox) | – | – | `/api/habits/*` |
| Event Tracking | Activity logging, activity history, streak reads | `tracking` (+ outbox) | `tracking-streaks` | `streak-processor` | `/api/tracking/*` |
| Challenge | Challenges, enrollment, leaderboards, badge rules | `challenge` (+ outbox) | `challenge-progress` (D23) | `challenge-processor` | `/api/challenges/*` |
| Insight | Individual analytics, team aggregates | – | `insight-user-daily`, `insight-team-daily` | `analytics-aggregator` | `/api/insights/*` |
| Notification | Reminders and milestone messages, delivered as structured log entries | – | `notification-reminders` (D26) | – | none (no public API) |

**No Lambda runs inside the VPC.** All three Lambdas touch only DynamoDB and EventBridge.
- `challenge-processor` doesn't read the `challenge` database.
- Instead it keeps its own projection of enrollments in `challenge-progress`. It builds the
  projection from `ChallengeJoined` events, which carry the challenge fields that scoring needs
  (D14).

### 3.1 Service internal structure (D16)

**Strategic DDD applies everywhere:**
- Each service is one bounded context, using the vocabulary from section 2.
- Contexts integrate only through contracts and integration events.
- There is no shared domain model (section 7).

**Tactical DDD applies wherever there are business rules to protect:**

| Service | Style | Domain model |
|---|---|---|
| Habit | Domain model | `Habit` aggregate (status `active` → `completed`, visibility), plus value objects such as `ActivityType` and `Visibility` |
| Event Tracking | Domain model | `ActivityEntry` aggregate (`done` ⇄ `missed`, `previousStatus`, one entry per habit per day). Streak rules are a pure domain service, reused by `streak-processor` through the same specification and tests |
| Challenge | Domain model | `Challenge` and `Enrollment` aggregates (time window, one enrollment per user). Badge rules are a domain policy over the static rule JSON |
| Identity | Domain model | `User` aggregate (role and managed team, `active` ⇄ `deactivated`, the last active administrator) and `Team` aggregate, plus value objects `EmailAddress`, `UserRole` and `AccountStatus`. It publishes no integration events, so its aggregates raise none |
| Insight | Query model | Read-side projections kept by `analytics-aggregator`. k=3 suppression is one explicit policy class, `TeamAggregatePolicy` (D25) |
| Notification | Event handlers | Each handler either updates the worker's own projection (habits, logged days, participants) or writes notification log entries. The only rules are pure functions: the milestone thresholds and the reminder plan |

**Rules for the four domain-model services:**
- **Layout:** one project, with `Domain/`, `Application/` and `Infrastructure/` folders, plus
  `Api/` for endpoint mapping. Don't split it into one project per layer.
- **Dependencies:** `Domain/` references nothing beyond the base class library. It has no
  ASP.NET Core, EF Core or AWS SDK dependencies.
- **Aggregates:** aggregates enforce their own invariants and raise domain events.
- **Events:** `Application/` turns domain events into outbox integration events (section
  4.3), in the same transaction as the change.
- **Application:** one handler class per use case, with no mediator library. Handlers return
  results, never HTTP types; `Api/` maps results to responses.
- **Repositories:** one per aggregate, defined in `Domain/` and implemented in
  `Infrastructure/`. Read-only queries may skip the repository.
- **Tests:** domain rules get plain unit tests with no host and no database. This is the
  quality gate for streak, badge and aggregation rules.

**Query models (Insight)** use the same `Application/`, `Infrastructure/` and `Api/` folders and
rules, without `Domain/`: there are no aggregates to protect. Insight's own rules (the minimum group
policy and who may read which team) live in `Application/Privacy/` as plain classes with unit tests
(`specs/006-insights-manager-view` research R2).

## 4. Communication

### 4.1 Browser to services (north-south)

| Path | CloudFront behavior | Target |
|---|---|---|
| `/*` | S3 origin (private bucket, Origin Access Control). A CloudFront Function rewrites SPA routes to the fallback page `200.html` | SvelteKit static build |
| `/api/<service>/*` | ALB origin, caching disabled, forwards `Authorization` and the query string | ALB listener rule → service target group |

- **Same origin:** the browser sees one origin (`https://<id>.cloudfront.net`), so CORS isn't
  needed.
- **With the ALB as the edge (D36, the assignment deployment):** the ALB makes the same split
  itself. The five services' rules take `/api/<service>/*` without the origin header, and a
  catch-all rule (priority 1000, `/*`) forwards everything else to the site proxy. That's one
  nginx Fargate task that reads the static build from the private bucket through the S3 gateway
  endpoint and answers SPA routes with `200.html`. The browser sees one origin,
  `http://<alb-dns-name>`.
- **Path prefixes:** the ALB doesn't strip them. Each service declares its prefix once in
  code, and BuildingBlocks applies it. The prefix is the same in every environment, so it
  isn't configuration.
- **Health checks:** each target group checks `/health` on the container directly.

### 4.2 Service to service (east-west)

- **The one sync call:** Event Tracking → Habit (`GET /api/habits/{id}`). It forwards the
  caller's JWT so Habit enforces ownership itself. The response supplies the habit's
  `activityType`.
- **Discovery:** ECS Service Connect in AWS and Compose DNS locally, using the same names
  (`http://habit:8080`). The base URL comes from configuration (D2).

### 4.3 Events (async)

**Bus and rules:**
- Custom EventBridge bus `teampulse`.
- Events use `source = teampulse.<service>` and `detail-type = <EventName>`.
- Rules match **only on `source` + `detail-type`**. This keeps the local dispatcher's matching
  identical to EventBridge's (D4).
- The rules live in one file, `contracts/events/routing.json`. Both the CDK app and the local
  dispatcher read it (DRY).

**Envelope** (the EventBridge `detail`):

```json
{
  "eventId": "6f1c…",
  "schemaVersion": 1,
  "occurredAt": "2026-11-23T10:15:00Z",
  "correlationId": "…",
  "traceparent": "00-…",
  "data": { }
}
```

**Event catalog** (JSON Schemas in `contracts/events/`):

| detail-type | Source | `data` fields | Consumers |
|---|---|---|---|
| `HabitCreated`, `HabitArchived` | habit | habitId, userId, teamId, activityType, visibility | Notification (reminder projection) |
| `HabitCompleted` | habit | habitId, userId, teamId, activityType | challenge-processor (badges), analytics-aggregator, Notification |
| `ActivityLogged` | tracking | activityId, habitId, userId, teamId, activityType, status (`done` / `missed`), previousStatus, activityDate | streak-processor, challenge-processor, analytics-aggregator, Notification |
| `StreakUpdated` | tracking (Lambda) | userId, teamId, habitId, currentStreak, longestStreak | challenge-processor, analytics-aggregator, Notification |
| `ChallengeJoined` | challenge | challengeId, userId, teamId, activityType, startDate, endDate, target, joinedOn | challenge-processor (enrollment projection, D14), Notification |
| `ChallengeProgressUpdated` | challenge (Lambda) | challengeId, teamId, score (total counted days), percentComplete, participants | Notification (applies the minimum group size of 3 before showing anything) |
| `BadgeAwarded` | challenge (Lambda) | userId, badgeId | Notification |
| `ReminderDue` | scheduler (`teampulse.scheduler`): a daily scheduled rule, straight to the notification queue (D28) | scheduledAt (the reminders are for its UTC date) | Notification |

**Payload rules:**
- Events carry IDs and categorical fields only. Free text such as habit names or notes never
  appears in an event (Principle I; see the constitution follow-up in section 12).
- `previousStatus` is set when an entry's status changes (for example missed → done), so
  aggregators can reverse the old count.

- `StreakUpdated.currentStreak` is the run ending on the habit's latest done day, as the entries
  stand after the change (0 after a later missed day). It isn't adjusted for time passing: Event
  Tracking's streak reads decide whether a run is still current on the member's calendar
  (`specs/004-event-pipeline-streaks` research R7).

**Delivery:**
- **Lambda targets:** asynchronous invoke with a retry policy (2 retries, 6-hour maximum event
  age) and the function's own SQS dead-letter queue, `<function>-dlq` (D22).
- **Events that can never succeed** (failed envelope or schema check, unsupported schema
  version) are sent to that queue by the consumer itself, without retries (D22).
- **Notification:** consumes its SQS queue, `notification`. Each rule targeting it has one queue
  target. The queue's redrive moves a message to `notification-dlq` after 5 receives, and the
  worker sends events that can never succeed there itself, at once, in the D22 format
  (`specs/007-notifications-reminders` research R3).
- **Idempotency:** the Lambda consumers record each `eventId` with a conditional write and a TTL. Counter
  updates and the marker are written in one `TransactWriteItems` call, so a redelivered event
  is a no-op (Principle IV). The marker also holds the events the change publishes, until the
  bus accepts them, so a crash between the commit and `PutEvents` can't lose them (D21).
- **Events that change nothing:** when a consumer finds nothing to write and nothing to publish (a
  stale change, a badge already held), it writes no marker. Consumer state only moves forward, so
  a redelivery is again a no-op (`specs/005-challenges-leaderboards-badges` research R12).
- **Notification deduplicates notifications, not events (D29):** its projection writes commute,
  and each notification is written through a claim on its identity (`reminder:<userId>:<date>`
  and so on), so a redelivered event, a republished one or a repeated reminder run writes nothing
  new.

**Outbox:** Habit, Event Tracking and Challenge write events to an outbox table in the same
transaction as their data change. A background publisher from BuildingBlocks forwards them to
EventBridge. This guarantees "persist first, then publish" without losing events.

### 4.4 End-to-end flow: logging an activity

```mermaid
sequenceDiagram
  autonumber
  actor E as Employee
  participant W as Web
  participant T as Event Tracking
  participant H as Habit
  participant DB as RDS (tracking)
  participant B as EventBridge
  participant S as λ streak-processor
  participant C as λ challenge-processor
  participant A as λ analytics-aggregator
  participant N as Notification
  E->>W: Mark habit as done
  W->>T: PUT /api/tracking/habits/{id}/entries/{date} (JWT)
  T->>H: GET /api/habits/{id} (forwarded JWT)
  H-->>T: ownedByCaller, status, activityType, createdAt
  T->>DB: insert or update entry + outbox row (one transaction)
  T-->>W: 201 Created / 200 OK
  T->>B: ActivityLogged (outbox publisher)
  par streaks
    B->>S: ActivityLogged
    S->>B: StreakUpdated
  and challenges
    B->>C: ActivityLogged
    C->>B: ChallengeProgressUpdated / BadgeAwarded
  and analytics
    B->>A: ActivityLogged
  end
  B->>N: milestone events (via SQS)
  N->>N: write structured notification log entry
```

## 5. Security and privacy

**Authentication (D5):**
- Identity signs JWTs with **RS256**. The private key lives only in Identity's secret.
- Claims: `sub`, `role`, `team_id`, `managed_team_id` (managers only), `iss`, `aud` and `exp`
  (60 min).
- No refresh tokens (YAGNI). The user logs in again when the token expires.
- Other services validate tokens with the **public key from configuration**, through
  BuildingBlocks. Validation needs no runtime call to Identity.

**Where privacy is enforced (Principle I):**

| Data | Who can read it | Where it's enforced |
|---|---|---|
| Private habits, activity entries, streaks, badges, individual analytics | The owner only | Owning service filters by `sub` |
| Team-shared habits | Members of that team | Habit filters by `team_id` |
| Team aggregates (Insight) | Team members, the team's manager, admins | Insight. Buckets of one day and one activity type, each withheld when it has fewer than **k = 3** distinct contributors (an empty bucket too). Combined figures (a day across types, totals over a range) are built only from shown buckets, so nothing withheld can be recovered by subtraction (D25) |
| Challenge leaderboards | Every signed-in user | Challenge. **Team-level scores only** ("team competitions"), no individual ranking. A team with fewer than **k = 3** participants is listed without figures and unranked, for every reader |
| Notification log entries | Operators only | A dedicated log group, `/teampulse/notifications` (AWS), or the Loki label `teampulse_log_stream="notifications"` (local), separate from operational logs (D27). Entries are keyed by opaque user ID and contain only categorical content (`contracts/notifications/notification-entry.schema.json`). No service offers an operation that returns them. Team figures only for teams of 3 or more participants, and only to those participants |

**Secrets and config:**
- **Secrets Manager** holds per-service DB credentials and the JWT private key.
- **Plain environment variables** hold non-secret config, including the JWT public key and
  service URLs.
- **Locally**, a `secrets-init` container takes the place of Secrets Manager (D15).
  - On first start it generates the secrets into Docker volumes.
  - Each consumer mounts only its own volume, and services read the files through
    configuration.
  - An optional, uncommitted `.env` holds non-secret overrides, such as ports. A
    `.env.example` is committed.

**In transit:**
- Browser to CloudFront uses TLS.
- RDS enforces TLS (`rds.force_ssl`).
- AWS SDK calls use HTTPS.
- CloudFront to ALB is plain HTTP, because there's no custom domain. See D3 for the
  mitigations.
- With the ALB as the edge (D36), browser to ALB is plain HTTP too, for the same reason. This
  is the assignment deployment's exception to the HTTPS rule (constitution v1.4.0). The
  production target keeps CloudFront.

## 6. Observability

| Concern | Local (Docker Compose) | AWS |
|---|---|---|
| Logs | Services write JSON to stdout and export OTLP to the OTel Collector, which forwards to **Loki**. View in **Grafana** | stdout → `awslogs` driver → CloudWatch Logs (7-day retention) |
| Traces | OTLP → OTel Collector → **Jaeger** | Not deployed. Every log entry carries the trace ID, so a request can be followed in CloudWatch Logs Insights |
| Metrics and alarms | – | CloudWatch: built-in ALB, SQS, Lambda and ECS metrics, plus log metric filters |
| Notifications | Log entries in Loki under their own label, from a dedicated OTLP logger in the worker (D27) | Log entries in their own CloudWatch Logs group, written with `PutLogEvents` (D7, D27) |

**Correlation:**
- Every request gets a correlation ID and W3C `traceparent` from BuildingBlocks middleware.
- Both are copied into the event envelope, so a trace continues through EventBridge and the
  Lambdas.

**CloudWatch alarms** (fits the free tier's 10 alarms):

| Alarm | Metric |
|---|---|
| ALB p95 latency | `TargetResponseTime` |
| API failures | `HTTPCode_Target_5XX_Count` |
| Authentication failures | Log metric filter on `auth_failed` events |
| Notification queue depth | `ApproximateNumberOfMessagesVisible` |
| Dead-letter queue not empty | Visible messages on each DLQ: one alarm per queue (4), so the alarm names the failing consumer |
| Lambda errors | `Errors`, account-wide (one metric for the three functions) |
| Service restarts | ECS task-stopped events with stop code `EssentialContainerExited` or `TaskFailedToStart`, via an EventBridge rule, a log group and a metric filter |

Seven kinds, ten alarms: exactly the free tier's ten alarm metrics. Thresholds are in
`specs/008-aws-deployment/data-model.md` section 10. There is one dashboard covering all of these.

## 7. Shared building blocks (DRY without coupling)

**`TeamPulse.BuildingBlocks`** is a .NET class library referenced as a project by every
service. A service wires everything with
`builder.AddTeamPulseDefaults(new TeamPulseServiceDescriptor(name, pathPrefix))` and
`app.UseTeamPulseDefaults()`. The descriptor holds the service's name and its path prefix,
which is null for Notification. It contains:
- JWT bearer validation and authorization policies (`employee`, `manager`, `admin`)
- Correlation-ID and `traceparent` middleware
- Global exception handling that returns ProblemDetails
- Structured JSON logging and OpenTelemetry tracing and logging (OTLP exporter switched on by
  config)
- Health checks
- OpenAPI setup
- Path-prefix configuration
- Typed options binding
- The event envelope, `EventEnvelope<TData>` (D17). The outbox that writes it lives in
  Persistence (D20)
- Handler results (`Result<T>`, `Failure`, `FieldErrors`) and their mapping to ProblemDetails.
  They moved here from Identity in slice 4, when Habit and Event Tracking needed them
- The caller middleware (`TeamPulseAuthMiddleware`): after JwtBearer has validated the token, it
  resolves the `CallerContext` once per request and adds the caller's opaque IDs and role to the
  log scope and the trace (D19)
- Security primitives for the token issuer (D18): password hashing, the signing key options and
  the RS256 token issuer, plus client-address resolution behind proxies

**`TeamPulse.BuildingBlocks.Persistence`** is a second library, for the services that own a
Postgres database (Identity, Habit, Event Tracking, Challenge). Keeping it separate keeps EF Core
and Npgsql out of Insight and Notification (D18). It contains:
- `Database__*` options with startup validation, and the connection string
- A database initializer that waits for Postgres, applies migrations, then runs the service's
  seeders before the web server starts
- Unique-violation detection for `DbUpdateException`
- EF Core log filters that keep migrations and drop per-command logs
- The transactional outbox (D10, D20): the `outbox_messages` mapping each publishing service adds
  to its own `DbContext`, recording events in the same transaction as the change, and the
  background publisher that sends them to EventBridge with `PutEvents`

**`TeamPulse.BuildingBlocks.DynamoDb`** is a third library, for the services that read DynamoDB
(Event Tracking and Challenge, then Insight and Notification). Keeping it separate keeps the AWS
DynamoDB SDK out of Identity and Habit, and EF Core out of Insight and Notification (D24). It
contains:
- The store options (table name, `ServiceUrl`, region, timeout) bound from a section the service
  names, with startup validation
- The client: placeholder credentials when `ServiceUrl` is set (local), otherwise the default chain
  (the task role)
- A background warm-up read, so a fresh container's first request doesn't pay for the SDK's setup
- The classification of SDK failures into "store unavailable" kinds that handlers map to `503`

**Rules for the libraries:**
- Cross-cutting plumbing only.
- No domain types, shared entities, base repositories or shared request/response classes.
  Services are coupled only through contracts (Principle III).
- Generic contract primitives are allowed (D17), because they describe shape, not business data:
  - `EventEnvelope<TData>`: the envelope every publisher writes and every consumer reads
  - `PagedResponse<T>` (`items`, `page`, `pageSize`, `total`): the shape of every list endpoint
  - `CallerContext` and `ProblemDetails`, which the library already provides

  Business DTOs (`HabitDto`, `ChallengeDto` and so on) and event `data` payloads stay in the
  service that owns them. A caller declares only the fields it reads. The frontend generates its
  TypeScript types from `contracts/openapi/*.yaml` instead of writing them by hand.
- Code moves into a library when a second service needs it, or when it is security or
  infrastructure plumbing that should exist once and be reviewed once (D18).

**`backend/lambdas/shared`** (`@teampulse/lambda-shared`) is a small Node module bundled into each
Lambda. Its `createConsumer` wraps a consumer's `process` function with:
- envelope and schema checks, dead-lettering invalid events without retries (D22)
- the idempotency marker with the consumer outbox (D21)
- the event publisher
- a JSON logger
- trace propagation

The contract is `specs/004-event-pipeline-streaks/contracts/consumer-module.md`.

**`frontend/ui-components`** is the Stencil library. Design tokens are CSS custom properties
defined here once.

## 8. Frontend

- **App:** SvelteKit with Svelte 5 runes and `adapter-static`.
- **Routes:**
  - `/signin` and `/register` (public; a signed-in user goes to `/`)
  - `/` dashboard
  - `/habits`, with `/habits/new`, `/habits/[habitId]`, `/habits/team` and `/habits/history`
    (slice 4, `specs/003-habits-activity-logging/contracts/web-routes.md`)
  - `/challenges`, with `/challenges/[challengeId]` and `/challenges/badges` (slice 6,
    `specs/005-challenges-leaderboards-badges/contracts/web-routes.md`)
  - `/analytics`: the member's own analytics and their team's aggregates, for every role (slice 7,
    `specs/006-insights-manager-view/contracts/web-routes.md`)
  - `/admin`, with `/admin/teams`, `/admin/users` and `/admin/challenges` (administrators only)
  - `/manager` ("Team view"): team aggregates for managers (their managed team) and
    administrators (any team) (slice 7)
- **Sessions:** every route except `/signin` and `/register` needs a valid session, kept in
  `sessionStorage`. Without one, the app sends the visitor to `/signin?returnTo=<path>` and back
  afterwards (slice 3, `specs/002-identity/contracts/web-routes.md`).
- **Navigation:** filtered by role. This is a convenience; access is enforced by the APIs.
- **Components:** the Stencil library provides leaderboard tables, progress rings, progress
  cards and trend charts as custom elements, consumed by the app. npm workspaces link the two.
  Since slice 10 it also holds every reusable piece of UI: the week ribbon (the one logging
  control, 7 days with today last) and the page header, section, empty state, confirmation dialog,
  button, form field and form layout. The app keeps only route-specific components (D35,
  `specs/009-ui-makeover-standards/contracts/ui-components.md`).
- **Search and filter controls:** activity type, challenge status and date range. They're
  reactive (`$state` / `$derived`) and reflected in URL query parameters.

## 9. Deployment

### 9.1 Local: Docker Compose

`docker compose up` runs everything with no AWS account (Principle V):

| AWS | Local stand-in |
|---|---|
| CloudFront + S3 | `nginx` serves the static build at `/` |
| ALB path routing | The same `nginx`, proxying `/api/<service>/*` |
| ECS Fargate + Service Connect | Compose services with Compose DNS |
| RDS PostgreSQL | `postgres`. An init script creates one DB and user per service |
| DynamoDB | `amazon/dynamodb-local` |
| EventBridge rules + Lambda + scheduled rule | `event-dispatcher` (Node, D4) |
| SQS | ElasticMQ (SQS-compatible) |
| Secrets Manager | `secrets-init`: generated, uncommitted secret files in per-consumer Docker volumes (D15) |
| CloudWatch Logs / tracing | OTel Collector → Loki and Jaeger, viewed in Grafana |

**How `event-dispatcher` works:**
- It implements EventBridge's `PutEvents` API.
- It routes events using `contracts/events/routing.json`.
- It invokes the Lambda handlers in-process, with EventBridge-shaped events, after answering
  `PutEvents`. Each delivery is independent.
- It retries a failed invocation as Lambda's async invoke does (2 retries, with delays of seconds
  instead of minutes). Then it sends the event to the function's dead-letter queue in ElasticMQ,
  in Lambda's dead-letter message format (D22).
- At startup it creates the DynamoDB tables in `infra/local/dynamodb/tables.json`, standing in for
  the CDK.
- It exports its own and the hosted functions' logs and spans over OTLP to the collector, so
  they reach Loki and Jaeger like the services' do.
- It forwards events matching an `sqs` target to the ElasticMQ queue, with the same body
  EventBridge writes to an SQS target, after answering `PutEvents`.
- It reads `contracts/events/schedules.json` and, once a day at each schedule's UTC time, writes the
  schedule's message (`ReminderDue`) straight to its queue, as the scheduled rule does in AWS
  (D28).
- Locally only, it keeps the newest 500 accepted events in memory and serves them at
  `GET /_local/events`. It also lists a function's or a queue's dead-letter queue, without
  removing anything, at `GET /_local/dead-letters`, and sends a schedule's message for a chosen
  day at `POST /_local/schedules/{name}/run`. The smoke checks use all three (slices 4, 5 and 8).
  EventBridge has no equivalent, and no service calls them.
- Pending retries live in memory and are lost if the dispatcher restarts. ElasticMQ keeps its
  messages in memory. Both are local-only limitations.

Services and Lambdas reach the stand-ins by overriding the AWS SDK endpoint through
configuration.

### 9.2 AWS

The network comes in two variants, built from the same CDK app. One context value switches
between them (D13):
- **Production target (`egress=nat-gateway`):** app subnets are private and reach AWS APIs
  through a NAT Gateway.
- **Assignment deployment (`egress=public`, the default):** this is what is deployed for the
  assignment and what the deployment screenshots show. It drops the NAT Gateway to save cost.
  App subnets route straight to the Internet Gateway, and each task gets a public IPv4
  address.

**Production target:**

```mermaid
flowchart TB
  internet(("Internet")) -->|HTTPS| cf["CloudFront (*.cloudfront.net certificate)"]
  cf --> s3[("S3 bucket: private, OAC")]
  subgraph vpc["VPC 10.0.0.0/16, 2 AZs"]
    igw["Internet Gateway"]
    subgraph pub["Public subnets"]
      alb["ALB :80"]
      nat["NAT Gateway (1 AZ)"]
    end
    subgraph appnet["Private app subnets"]
      svc["ECS Fargate services + Service Connect"]
    end
    subgraph datanet["Private data subnets (no internet route)"]
      rds[("RDS PostgreSQL")]
    end
    gwe["Gateway endpoints: S3, DynamoDB"]
  end
  cf -->|"HTTP + X-Origin-Verify header"| alb
  alb --> svc
  svc --> rds
  svc -->|"ECR, Secrets Manager, EventBridge, CloudWatch"| nat
  nat --> igw
  svc --> gwe
```

**Assignment deployment (deployed, `egress=public` and `edge=alb`, D36):**

```mermaid
flowchart TB
  internet(("Internet")) -->|HTTP| alb
  subgraph vpc["VPC 10.0.0.0/16, 2 AZs"]
    igw["Internet Gateway"]
    subgraph pub["Public subnets"]
      alb["ALB :80 (the edge)"]
    end
    subgraph appnet["App subnets (IGW route, public IPv4 per task, inbound only from ALB)"]
      svc["ECS Fargate services + Service Connect"]
      proxy["site-proxy (nginx)"]
    end
    subgraph datanet["Private data subnets (no internet route)"]
      rds[("RDS PostgreSQL")]
    end
    gwe["Gateway endpoints: S3, DynamoDB"]
  end
  s3[("S3 bucket: private, reads only via the S3 endpoint")]
  alb -->|"/api/*"| svc
  alb -->|"/* (catch-all)"| proxy
  proxy --> gwe
  gwe --> s3
  svc --> rds
  svc -->|"ECR, Secrets Manager, EventBridge, CloudWatch"| igw
  svc --> gwe
```

| Aspect | Production target | Assignment deployment |
|---|---|---|
| App subnet egress | NAT Gateway in a public subnet | Direct route to the Internet Gateway |
| Task addresses | Private only | Private, plus one public IPv4 per task |
| Inbound to tasks | `svc-sg` only: 8080 from `alb-sg` and `svc-sg` | The same `svc-sg` rules |
| App subnet NACL | Default | 8080 only from the public and app subnet CIDRs. Otherwise only ephemeral return traffic |
| Edge (`edge`, D36, a separate switch) | CloudFront in front of S3 and the ALB, HTTPS | The ALB, HTTP, with the site proxy serving the bucket |
| Data subnets | No internet route | No internet route |

The security groups are identical in both variants, so the tasks accept no inbound traffic
from the internet even when they have public addresses (constitution Principle VI).

**Subnet plan:** each tier has one `/24` subnet per AZ. The ranges follow the order in which
CDK allocates them (public, then app, then data), so the CDK app needs no explicit ranges.
The drawn version, with both variants, is
[aws-architecture.drawio](aws-architecture.drawio).

| Tier | AZ a | AZ b | Route table | Default route: assignment / production | NACL | Hosts |
|---|---|---|---|---|---|---|
| Public | `10.0.0.0/24` | `10.0.1.0/24` | `rt-public-a`, `rt-public-b` (identical routes; the CDK gives each subnet its own table) | Internet Gateway / Internet Gateway | Default | ALB nodes. Production adds one NAT Gateway in AZ a |
| App | `10.0.2.0/24` | `10.0.3.0/24` | `rt-app-a`, `rt-app-b` | Internet Gateway / NAT Gateway | `nacl-app` / default | ECS Fargate tasks |
| Data | `10.0.4.0/24` | `10.0.5.0/24` | `rt-data-a`, `rt-data-b` | None / none | `nacl-data` | RDS. The DB subnet group spans both AZs; the instance is single-AZ |

- Every route table has the `10.0.0.0/16 → local` route.
- The S3 and DynamoDB gateway endpoints are associated with `rt-app-a` and `rt-app-b` only, as
  prefix-list routes. No subnet uses an interface endpoint (D13).
- The NACL rules below refer to these ranges: the public and app subnets together are
  `10.0.0.0/22`, and the app subnets are `10.0.2.0/23`.

**Security groups:**

| Security group | Inbound | Attached to |
|---|---|---|
| `alb-sg` | TCP 80 from the CloudFront origin-facing managed prefix list (`edge=cloudfront`, D3), or from `0.0.0.0/0` when the ALB is the edge (`edge=alb`, D36) | ALB |
| `svc-sg` | TCP 8080 from `alb-sg`, and from `svc-sg` (Service Connect) | ECS tasks |
| `db-sg` | TCP 5432 from `svc-sg` | RDS |

**Network ACLs:**
- **Data subnets:** allow only 5432 inbound from the app subnet CIDRs, plus ephemeral return
  traffic.
- **App subnets, assignment deployment:** allow 8080 only from the public and app subnet
  CIDRs. An explicit deny for 8080 from anywhere else comes before the rule that allows
  ephemeral return traffic.
- **Everywhere else:** default NACLs. Security groups do the fine-grained work there.

**IAM (least privilege):**
- Each ECS service has its own **execution role**: pull from ECR, write logs, read *its own*
  secrets.
- Each ECS service has its own **task role**:

| Task role | Permissions |
|---|---|
| Identity | No AWS permissions |
| Habit | `events:PutEvents` on the bus |
| Event Tracking | `events:PutEvents` + read `tracking-streaks` |
| Challenge | `events:PutEvents` + read `challenge-progress` |
| Insight | Read `insight-*` |
| Notification | Receive, delete and change visibility on its SQS queue, `sqs:SendMessage` on `notification-dlq`, read/write `notification-reminders`, `logs:CreateLogStream` + `logs:PutLogEvents` on `/teampulse/notifications` (D27). No read on any log group |

- Each Lambda has its own role covering only its tables, `events:PutEvents`, and
  `sqs:SendMessage` on its own dead-letter queue (D22).

**Compute and data:**
- **ECS Fargate:** ARM64 (D34), desired count 1 per service, with target-tracking auto scaling
  up to a maximum of 2 on CPU and ALB requests per target. Tasks get a public IPv4 address only
  in the assignment deployment.
- **ECR:** one repository per service, scan on push, and a lifecycle policy that keeps the last
  3 images. The deployment script pushes the images before the services are deployed (D30).
- **RDS:** PostgreSQL 18.6 `db.t4g.micro`, single-AZ, encrypted, `rds.force_ssl`. A one-off
  Fargate task creates each service's database and user before the services start (D31).
- **DynamoDB:** on demand, each table created from `infra/local/dynamodb/tables.json` (D33).
- **Lambda:** `nodejs26.x` on ARM64, bundled from the Lambda workspaces, outside the VPC.
- **Secrets:** generated in the account at first deployment; the signing key pair by a custom
  resource that returns only the public key (D32).

**The CDK app** (`infra/aws/`) has seven stacks: `Registry`, `Network`, `Data`, `Eventing`,
`Services`, `Frontend` and `Monitoring` (D6, D30). The details, settings and per-service
configuration are in `specs/008-aws-deployment/`.

### 9.3 Cost on an AWS free-tier account

Several required pieces are **not free**, even on the free tier. Approximate us-east-1 prices
(check current pricing):

| Resource | Approx. cost |
|---|---|
| ALB | ~$0.0225/h + LCUs |
| 6 Fargate tasks (0.25 vCPU / 0.5 GB, ARM64, about 20% below x86) | ~$0.06/h |
| Public IPv4: 2 for the ALB + 1 per task (assignment deployment) | $0.005/h each, ~$0.04/h for 8 |
| RDS `db.t4g.micro` | ~$0.016/h |
| DynamoDB on demand, Lambda, SQS, EventBridge at demo volumes | under $0.01/day |
| **Total running 24/7, assignment deployment** | **~$3.3–3.8/day** |
| Production target instead | About +$0.5/day: the NAT Gateway (~$0.045/h + data, plus its IPv4) minus the six task IPv4 addresses |

- **Credit-based Free Plan** (accounts created on or after 15 July 2025): this comes out of
  the $100–200 credits.
- **Legacy 12-month free tier:** it's billed.

**Policy:** deploy for testing and for the demo recording, then destroy the stack. This is
the main reason for IaC (D6).

## 10. Repository layout

The top level separates the backend, the frontend, infrastructure and documentation (D12).

```text
backend/                      everything that runs server-side
  TeamPulse.slnx              solution containing every .NET project
  Directory.Build.props       shared .NET build settings
  Directory.Packages.props    central NuGet package versions
  global.json                 .NET SDK pin (run dotnet commands from backend/)
  building-blocks/            TeamPulse.BuildingBlocks/, TeamPulse.BuildingBlocks.Persistence/
                              (EF Core and Postgres), TeamPulse.BuildingBlocks.DynamoDb/
                              (DynamoDB reads), TeamPulse.BuildingBlocks.Testing/
                              (shared test helpers), TeamPulse.BuildingBlocks.Tests/
  services/<service>/         TeamPulse.<Service>.Api/, TeamPulse.<Service>.Tests/,
                              Dockerfile (Notification: TeamPulse.Notification.Worker,
                              because it has no public API)
  lambdas/                    Node.js: streak-processor, challenge-processor,
                              analytics-aggregator, shared/
frontend/                     everything that runs in the browser
  web/                        SvelteKit app
  ui-components/              Stencil library + design tokens
infra/                        infrastructure, not application code
  local/                      local-only containers and config: gateway (nginx),
                              secrets-init, postgres init, event-dispatcher,
                              otel-collector, loki, grafana provisioning, smoke
  aws/                        AWS CDK app (TypeScript): bin/, src/stacks/, src/constructs/,
                              src/handlers/ (custom resources), db-bootstrap/, scripts/
                              (deploy, destroy, leftovers, verify, reminders), test/
contracts/                    shared by backend and frontend
  openapi/<service>.yaml      canonical API contracts (API docs deliverable)
  events/*.schema.json        event schemas
  events/routing.json         rules shared by CDK and event-dispatcher
  events/schedules.json       scheduled messages (ReminderDue) shared by CDK and event-dispatcher
  notifications/              the notification entry schema (D27)
docs/                         requirements, architecture, deployment (the AWS guide and
                              its screenshots)
specs/                        Spec Kit feature specs (path fixed by Spec Kit)
compose.yaml                  local stack entry point
package.json                  npm workspaces root (frontend, infra/local tools; later
                              backend/lambdas and infra/aws)
tsconfig.base.json            shared TypeScript settings
.editorconfig                 shared editor and analyzer settings
.github/workflows/            CI
```

- **Clear separation:** backend, frontend, infrastructure and documentation each have their
  own top-level folder. `contracts/` is the only shared folder, because both sides depend on
  it.
- **Self-contained services:** each service folder is one deployable unit containing its API
  project, its test project and its Dockerfile (Principle II). Service images build with
  `backend/` as their context.
- **Shared settings once:** .NET build settings, package versions and the SDK pin are set once
  in `backend/`. Node versions and the npm workspaces are set once at the root, because one
  lockfile covers the frontend and the Node infrastructure tools (D12).
- **Contracts:** feature plans update the canonical files in `contracts/`. A
  `specs/NNN-*/contracts/` folder can reference those files instead of copying them.

## 11. Delivery slices

1. **System design** (this document)
2. **Foundation:**
   - Solution layout, BuildingBlocks and a template service
   - Compose infrastructure: postgres, dynamodb-local, ElasticMQ, an `event-dispatcher`
     skeleton, nginx, and the OTel Collector with Jaeger, Loki and Grafana
   - SvelteKit shell and the Stencil library with design tokens
3. **Identity:** users, teams, roles, login and JWT issuing
4. **Habits and activity logging:** Habit plus Event Tracking, with the sync call and outbox
5. **Event pipeline:** EventBridge routing, `event-dispatcher` and `streak-processor`
6. **Challenges, leaderboards and badges** (`challenge-processor`)
7. **Insights and the manager view** (`analytics-aggregator`)
8. **Notifications and reminders**
9. **AWS deployment (CDK).** A throwaway deploy-and-destroy smoke test after slice 3 is
   recommended, to surface CloudFront, ALB and Service Connect issues early.

## 12. Decision log

| # | Decision | Status | Alternatives rejected and why |
|---|---|---|---|
| D1 | **API gateway = ALB path-based routing.** nginx copies the rules locally | Accepted | Amazon API Gateway and YARP: an extra moving part or a seventh service, with no requirement driving it |
| D2 | **Service discovery = ECS Service Connect** in AWS, Compose DNS locally, with identical names | Accepted | Cloud Map DNS: no traffic metrics or retries. Internal ALB: costs an extra ALB |
| D3 | **HTTPS through CloudFront's default certificate**, with no custom domain. CloudFront fronts both S3 and the ALB. The ALB is reachable only from the CloudFront prefix list and must see a secret `X-Origin-Verify` header | Accepted: the production target (`edge=cloudfront`); the assignment deployment uses D36 | ACM on the ALB needs a domain. CloudFront VPC origins with an internal ALB would contradict the case study's "ALB in public subnets". **Trade-off:** the CloudFront-to-ALB hop is HTTP |
| D4 | **Local event stand-ins = custom `event-dispatcher` (speaks the EventBridge `PutEvents` API) + DynamoDB Local + ElasticMQ (speaks the SQS API)**. Services and Lambdas run the same AWS SDK code locally and in AWS; only endpoints change | Accepted | **RabbitMQ:** a real broker with a good UI, but EventBridge and SQS are mandatory in AWS. Every publisher and consumer, in .NET and Node, would need a second transport adapter, and the AWS path would first run at deployment. **LocalStack:** since 2026.03 it requires an account auth token, so every grader would need a LocalStack account, and pinning an old community image is unsupported. **Floci / LocalEmu:** young third-party projects. **Real AWS for local dev:** breaks Principle V |
| D5 | **JWT: RS256, public key distributed through config**, no JWKS fetch, no refresh tokens | Accepted | JWKS discovery: a runtime dependency on Identity. HS256 shared secret: every service could mint tokens |
| D6 | **IaC = AWS CDK (TypeScript)**, split into stacks: network, data, eventing, services, frontend. Lets the stack be deployed for testing and the demo, then destroyed to save free-tier credits. Revised 2026-12-05 by slice 9: two more stacks, registry and monitoring (D30) | Accepted | Console only: slow and error-prone to rebuild about 50 resources after every teardown, and IAM least privilege is hard to get right by hand. Terraform: a new language with no extra benefit here |
| D7 | **Notifications are delivered as structured log entries** (CloudWatch in AWS, Loki locally) | Accepted | SES email and in-app inbox: not needed for the assignment |
| D8 | **Observability = OpenTelemetry → Jaeger + Loki + Grafana locally, CloudWatch in AWS.** Jaeger is not deployed to AWS | Accepted | X-Ray / ADOT sidecars: extra cost and setup that the case study doesn't require |
| D9 | **Lambdas belong to one service** and touch only its stores. No Lambda runs in the VPC (D14) | Accepted | Lambdas as shared workers: breaks data ownership (Principle II) |
| D10 | **Transactional outbox** for every event publisher, implemented in BuildingBlocks | Accepted | Publishing after commit: an event is lost if the process dies in between |
| D11 | **Shared `BuildingBlocks` library** for cross-cutting plumbing only | Accepted | NuGet package: unnecessary in a single repo |
| D12 | **Repository layout = top-level `backend/`, `frontend/`, `infra/` and `docs/` folders, with self-contained service folders** (API project, tests and Dockerfile together) inside `backend/services/`. The .NET solution, shared build props, central package versions and SDK pin live in `backend/`. The npm workspaces root stays at the repository root (section 10). Revised 2026-11-25: the first version kept all code under one `src/` folder; the owner asked for a clear separation between backend, frontend, docs and the rest | Accepted | One `src/` folder for all code: mixes .NET and browser code in one tree. Flat `src/` + separate `tests/` (eShop style): splits each service across two trees. `apps/` + `packages/` (Nx/Turborepo style): a JavaScript convention, unusual for .NET services. An npm workspaces root inside `frontend/`: a second lockfile for the Node infrastructure tools |
| D13 | **Egress via the Internet Gateway for the assignment deployment.** App subnets get a direct IGW route and tasks get public IPv4 addresses. `svc-sg` and the app subnet NACL still admit inbound traffic only from the ALB and other services. The NAT Gateway variant stays the production target, selected by one CDK context value (section 9.2). Constitution v1.3.0 (Principle VI) allows this | Accepted | Managed NAT Gateway always: about $0.5/day more. NAT instance (~$0.22/day, keeps tasks private): an EC2 instance to patch and a single point of failure. VPC interface endpoints instead of NAT: about $0.24/day each per AZ, and at least six are needed |
| D14 | **`challenge-processor` keeps its own enrollment projection** in `challenge-progress` (DynamoDB, D23). It builds it from `ChallengeJoined` events, which carry the challenge's activity type, dates, target and the member's join date. No Lambda runs in the VPC | Accepted | Reading the `challenge` database through a read-only user: needs VPC placement, plus, with D13, paid Secrets Manager and EventBridge interface endpoints (~$0.48/day). **Trade-off:** the projection is eventually consistent, so progress trails a join by a few seconds. Revised 2026-12-02 by slice 6: the processor also keeps every member's day statuses for 10 days and a per-member lock, so an activity logged at the moment of joining, or earlier on the join day, is no longer missed (`specs/005-challenges-leaderboards-badges` research R6) |
| D15 | **Local secrets are generated, not hand-written.** A `secrets-init` container generates them on first start (all-or-nothing) and copies each consumer's files into that consumer's own volume. Services read them with the key-per-file configuration provider, which is absent in ECS, so local and cloud differ only in configuration | Accepted | `.env` with hand-picked or committed example passwords: commits secrets or adds a manual step. One shared volume: every container could read Identity's signing key. Compose volume `subpath` and one-shot init containers: known Docker problems (feature 001 research R7) |
| D16 | **Strategic DDD for every service; tactical DDD for Identity, Habit, Event Tracking and Challenge** (section 3.1). These four use aggregates, value objects, repositories and (where they publish) domain events, in one project with `Domain/`, `Application/`, `Infrastructure/` and `Api/` folders. Insight and Notification stay as query models and event handlers. Revised 2026-11-27: Identity was a transaction script; the owner asked for the domain model, because its role, managed-team and last-administrator rules are invariants worth protecting | Accepted | Full tactical DDD in all six services: ceremony with no invariants to protect in Insight and Notification. One project per layer (Clean Architecture style): four projects per service, with no benefit at this size. No domain layer at all: the streak, status, badge and role rules would leak into endpoints and become hard to unit test |
| D17 | **Generic contract primitives may be shared in BuildingBlocks; business DTOs may not** (section 7). `EventEnvelope<TData>` and `PagedResponse<T>` are shared. Each service owns its request, response and event-payload types; the frontend generates its types from the OpenAPI files | Accepted | A shared business-DTO library: one change forces every service that references it to rebuild and redeploy together (breaks Principle II), and the C# classes become a second source of truth beside `contracts/` (Principle III). Most event consumers are Node Lambdas, which couldn't use C# DTOs anyway |
| D18 | **Shared plumbing is split by dependency: `TeamPulse.BuildingBlocks` (ASP.NET Core only) and `TeamPulse.BuildingBlocks.Persistence` (EF Core and Npgsql).** The database options and initializer live in Persistence; password hashing, the signing options, the token issuer and client-address resolution live in BuildingBlocks, although only Identity issues tokens today, so security code exists and is reviewed once (section 7) | Accepted | Keep them in Identity until a second service needs them: duplicates the database plumbing in slice 4 and scatters security code. One library with EF Core in it: drags EF Core and Npgsql into Insight and Notification, which have no Postgres database |
| D19 | **`TeamPulseAuthMiddleware` resolves the caller once per request**, after JwtBearer and before authorization. JwtBearer still validates the signature, lifetime and required claims; the middleware stores the `CallerContext` as a request feature and adds `callerId`, `callerRole` and `callerTeamId` to every log entry (names that never clash with an audit event's own `userId` and `role`) and to the trace. Every service gets it through `UseTeamPulseDefaults` | Accepted | Hand-written JWT validation in the middleware: re-implements security-critical code the framework gets right. Moving the required-claims check into the middleware: the fallback policy re-runs JwtBearer and would restore the rejected principal, and anonymous endpoints would start refusing requests that carry a stale token |
| D20 | **The transactional outbox and its EventBridge publisher live in `TeamPulse.BuildingBlocks.Persistence`**, which therefore also references `AWSSDK.EventBridge`. `EventEnvelope<TData>` stays in `TeamPulse.BuildingBlocks`, so code without EF Core can read and write envelopes. Every event publisher among the services (Habit, Event Tracking, Challenge) owns a Postgres database, and the outbox row must share that database's transaction (section 7). Added 2026-11-28 by slice 4 (`specs/003-habits-activity-logging/research.md`, R3) | Accepted | The outbox in `TeamPulse.BuildingBlocks`, as section 7 first listed it: drags EF Core into Insight and Notification, which D18 rejected. A third `Messaging` library: one more project for code that only the three Postgres services use, and the outbox can't be separated from its `DbContext` mapping anyway |
| D21 | **Consumers keep their own outbox in the idempotency marker.** The marker that a consumer writes in the same `TransactWriteItems` as its state change also holds the full envelopes of the events that change publishes. They are published after the commit, and the marker is then marked sent. A redelivered event whose marker is still unsent republishes them with the same `eventId`s and changes nothing else. Added 2026-11-30 by slice 5 (`specs/004-event-pipeline-streaks/research.md`, R5) | Accepted | Publish first, then commit: an event can go out for a change that then fails to commit. Accept the loss: badges, challenge progress and analytics would silently miss changes. DynamoDB Streams: a second Lambda and stream setup per table, with no practical local stand-in |
| D22 | **Each Lambda has its own SQS dead-letter queue (`<function>-dlq`), set as its async invoke `DeadLetterConfig`, and the consumer sends never-retry failures there itself.** Lambda's async invoke can't be told to skip retries, so a consumer that receives an event failing its envelope or schema check sends it to its queue with `ErrorCode: InvalidEvent` and returns. Locally the dispatcher reproduces the retries and the same message format in ElasticMQ. Each Lambda role adds `sqs:SendMessage` on its own queue. Added 2026-11-30 by slice 5 (research R3) | Accepted | `OnFailure` destinations: a second, wrapped message format to reproduce locally. One shared dead-letter queue: the "DLQ not empty" alarm couldn't say which consumer fails. Throwing on invalid events: three pointless attempts, minutes apart in AWS |
| D23 | **Challenge's high-throughput data lives in one DynamoDB table, `challenge-progress`**, with one item kind per purpose: the member lock, recent day statuses (10-day TTL), member progress with the enrollment projection (D14), team standings, badge awards and the consumer's processed-event records. It replaces the three tables section 3 first listed (`challenge-enrollments`, `challenge-progress`, `challenge-badges`). Added 2026-12-02 by slice 6 (`specs/005-challenges-leaderboards-badges/research.md`, R5) | Accepted | Three tables: the shared consumer module gives a consumer one table, and its processed-event record must commit in the same transaction as the change (D21), so three tables need a multi-table module and cross-table transactions. Three tables also need three bootstraps, three IAM grants and three slices of the free tier's shared provisioned capacity, for data that is always read and written together |
| D24 | **DynamoDB plumbing for .NET services lives in a third library, `TeamPulse.BuildingBlocks.DynamoDb`** (section 7). Event Tracking's streak-store client, options, warm-up and failure classification move there when Challenge, the second service reading DynamoDB, needs them. Added 2026-12-02 by slice 6 (research R13) | Accepted | Copy the code into each service: four copies of credential handling by slice 8. Put it in `TeamPulse.BuildingBlocks`: the DynamoDB SDK in Identity's and Habit's images. Put it in `TeamPulse.BuildingBlocks.Persistence`: EF Core and Npgsql in Insight and Notification, which D18 rejected |
| D25 | **Team aggregates are fixed daily buckets per activity type, and combined figures are built only from buckets that are shown.** A bucket (team, day, activity type) is withheld below 3 distinct contributors, including when it has none. A day across activity types and any total over a range sum only shown buckets, and count contributors as the union of theirs, so every number a reader sees is a sum of buckets they can also see. `TeamAggregatePolicy` in Insight is the only code that builds team figures. Added 2026-12-04 by slice 7 (`specs/006-insights-manager-view` clarification and research R7) | Accepted | Checking each figure on its own contributor count: the all-types figure minus the shown types, or one range minus an overlapping one, recovers a withheld bucket. Weekly buckets: fewer withheld figures in small teams, but a coarser trend that doesn't line up with a date range. Secondary suppression (withholding extra buckets so no difference isolates a small one): a search per response, hard to prove complete |
| D26 | **Notification's state lives in one DynamoDB table, `notification-reminders`**, with one item kind per purpose: habit records (one partition, so a reminder run reads them with one query), logged days (8-day TTL, partitioned by date), challenge participants, delivery claims and milestone records. Every write is a single item. Added 2026-12-04 by slice 8 (`specs/007-notifications-reminders/research.md`, R5) | Accepted | A table per item kind: five bootstraps, IAM grants and shares of the free tier's capacity for data one worker reads and writes. A Scan for the reminder run: reads every claim and day item too |
| D27 | **Notification entries are written through a sink chosen by configuration: a dedicated OpenTelemetry logger with its own resource (`teampulse.log_stream=notifications`, a Loki label) locally, and `PutLogEvents` to the `/teampulse/notifications` log group in AWS.** The worker's operational logs stay on stdout and its normal OTLP export. Each entry is flushed before it counts as written. The entry format is `contracts/notifications/notification-entry.schema.json`. Added 2026-12-04 by slice 8 (research R9) | Accepted | FireLens with Fluent Bit routing stdout by a field: a sidecar per task and a second log configuration. One stream filtered at query time: not dedicated, and access can't be restricted (Principle I). CloudWatch's OTLP endpoint: needs SigV4, which the .NET OTLP exporter doesn't do |
| D28 | **`ReminderDue` comes from an EventBridge scheduled rule on the default bus whose input transformer writes it straight to the notification queue, in the same shape as a routed event, with source `teampulse.scheduler` and `data.scheduledAt`.** Schedules are defined once in `contracts/events/schedules.json`, read by the CDK and by the local dispatcher, which fires them on a timer and can run one for a chosen day. Only daily UTC schedules are allowed. Added 2026-12-04 by slice 8 (research R10) | Accepted | EventBridge Scheduler onto the `teampulse` bus: its execution ID isn't a UUID, so the envelope check fails. A timer in the worker: not a scheduled rule, and fires once per task. A `date` field: neither a transformer nor Scheduler can format one. Schedules inside `routing.json`: that file describes rules on the `teampulse` bus |
| D29 | **Notification deduplicates notifications, not events.** Each notification has an identity (`reminder:<userId>:<date>`, `badge-awarded:<userId>:<badgeId>`, a milestone per habit or team), claimed with a conditional write and a 30-second lease before its entry is written and confirmed after. Milestone records keep the highest milestone announced, so a jump announces only the highest one. A crash between writing and confirming may repeat an entry; nothing is lost. Added 2026-12-04 by slice 8 (research R7, R8) | Accepted | An `eventId` marker as the Lambdas keep (D21): a repeated reminder run has a new `eventId` and would remind everyone again. Recording after writing: two concurrent copies both write. Recording before writing: a crash loses the notification |
| D30 | **Seven CDK stacks, deployed in a fixed order by one script.** `Registry` (the six ECR repositories), `Network`, `Data` (RDS, tables, every secret), `Eventing`, `Services`, `Frontend` and `Monitoring` (alarms, dashboard). `npm run deploy` deploys `Registry`, builds and pushes the `linux/arm64` images tagged with the commit, builds the frontend, then deploys every stack with that tag. Stacks are environment-agnostic and do no synthesis-time lookups, so CI synthesizes them without credentials. Added 2026-12-05 by slice 9 (`specs/008-aws-deployment/research.md`, R2) | Accepted | `DockerImageAsset` built by `cdk deploy`: the images land in the CDK's shared bootstrap repository, with no per-service scanning or lifecycle. Repositories inside the services stack: services would be created before their images exist. A CI/CD pipeline: out of scope, and it puts deploy rights next to a public repository. Alarms inside the services stack: every alarm change redeploys the services |
| D31 | **The per-service databases and users are created by a one-off Fargate task, `db-bootstrap`, run by a CDK custom resource before the services are created.** It uses the public `postgres` image from ECR Public and an idempotent script in `infra/aws/db-bootstrap/`. It runs in the app subnets with `svc-sg`, and is the only task that receives the RDS master password. The custom resource's handlers run outside the VPC and only start and poll the task. Added 2026-12-05 by slice 9 (research R7) | Accepted | An init container in each service's task: the master password in four tasks. A VPC-attached Lambda: no egress in the IGW variant without paid interface endpoints (D13, D14). The services creating their own databases: elevated credentials in every service. A manual `psql` step: the database is unreachable from outside by design |
| D32 | **Every secret is generated inside the account at first deployment and reaches its one consumer as an ECS secret.** Secrets Manager generates the passwords and the origin header value; a custom resource generates the RSA signing key pair, stores the private key in a secret and returns only the public key, which becomes plain configuration (D5). The origin header reaches CloudFront and the ALB as CloudFormation dynamic references, so no template holds a secret value. Values never change on a redeploy. Added 2026-12-05 by slice 9 (research R8) | Accepted | Generating the key pair on the deployer's machine and uploading it: the key passes through a disk and a shell history. SSM Parameter Store: the constitution names Secrets Manager. Rotation: not needed for a deploy-and-destroy demo |
| D33 | **DynamoDB tables are on demand, created by the CDK from `infra/local/dynamodb/tables.json`**, the file the local dispatcher uses, so the local and cloud tables are identical by construction. Replaces section 9.2's "provisioned at low capacity". Added 2026-12-05 by slice 9 (research R9) | Accepted | Provisioned 5 read and 5 write units per table (the free tier's 25 shared by five tables): the consumers' transactional writes cost double, so a walkthrough burst throttles, delays events and dead-letters them. On demand costs under a cent a day at demo volumes |
| D34 | **Fargate tasks and Lambdas run on ARM64 (Graviton).** Images are built with `docker buildx --platform linux/arm64`. Each service Dockerfile's SDK stage uses `FROM --platform=$BUILDPLATFORM`, so restore and publish run natively on any build machine; the output is framework-dependent and has no native dependencies, so it runs on either architecture. Compose builds are unchanged. Added 2026-12-05 by slice 9 (research R3) | Accepted | x86_64: about 20% more per vCPU-hour, and on Apple silicon the .NET SDK stage would run under QEMU, which is slow and unreliable. Multi-architecture images: there is one deployment target |
| D35 | **Reusable UI lives in the Stencil library, and the components added from slice 10 render in light DOM (`scoped: true`); the eight earlier ones keep shadow DOM.** A scoped component styles native controls the app slots in, so labels, `aria-describedby`, form submission and password-manager autofill work, and role-based tests find its controls. Every string a component shows is a property with an English default in its `messages.ts`. Added 2026-12-05 by slice 10 (`specs/009-ui-makeover-standards/research.md`, R2 and R4) | Accepted | Shadow DOM with form-associated custom elements: IDREFs don't cross the shadow root and autofill is unreliable. Converting the earlier eight to scoped: no gain, and it puts their contracts at risk. Shared CSS classes instead of components: the constitution asks for reusable UI as library components |
| D36 | **The assignment deployment's edge is the ALB itself (`-c edge=alb`, the default). CloudFront (D3) stays the production target (`-c edge=cloudfront`).** The new account's CloudFront access was held pending account verification (validation B2), so the deployed app is served without it. `alb-sg` admits TCP 80 from the internet, and the five API rules forward without the `X-Origin-Verify` condition. A catch-all rule (priority 1000, `/*`) sends everything else to `site-proxy`: one nginx Fargate task (ARM64, built by `cdk deploy` into the CDK asset repository) that reads the static build from the same private bucket through the S3 gateway endpoint. The bucket policy allows unsigned `s3:GetObject` only with `aws:SourceVpce` set to that endpoint, so Block Public Access stays on. The proxy applies the SPA fallback and the security headers that CloudFront's function and response policy applied. It is edge infrastructure, not a seventh backend service: no domain logic, no data, an empty task role. Identity's `SignIn__TrustedProxyHops` is 1 with the ALB alone and 2 behind CloudFront. Added 2026-12-07 | Accepted | **Trade-off:** the deployed app is plain HTTP (there is no custom domain for an ACM certificate), so the constitution's HTTPS rule has an assignment-deployment exception (v1.4.0). Passwords and tokens cross the internet unencrypted, which is acceptable only for a demonstration with generated accounts. **S3 static website plus CORS:** a public bucket, and CORS and a configurable API origin in the app and five services. **nginx with the build baked in:** the frontend would no longer be on S3. **Waiting for verification:** blocks the deliverable on AWS Support |

The constitution was amended to v1.2.0 to match this design: event payload and notification
log rules in Principle I, Lambda ownership in Principle II, and CDK in the platform
constraints. It was amended to v1.3.0 for D13: Principle VI now allows Internet Gateway egress
for the assignment deployment, as long as services accept inbound traffic only from the load
balancer. It was amended to v1.4.0 for D36: in Principle VI, the assignment deployment may serve the
ALB as an HTTP edge, while the production target keeps HTTPS through CloudFront.

## 13. Resolved questions

| # | Question | Resolution |
|---|---|---|
| Q1 | Jaeger in AWS? | Local only (D8) |
| Q2 | CDK or console? | CDK (D6) |
| Q3 | Local event stand-ins? | Custom dispatcher + DynamoDB Local + ElasticMQ (D4) |
| Q4 | `done` vs `completed`? | `done` / `missed` apply to one task (activity entry). `completed` applies to the whole habit (section 2) |
| Q5 | Team model? | One team per user, chosen at registration. Admins create teams and challenges. Employees join challenges themselves |
| Q6 | Leaderboard granularity? | Team-level scores only |
| Q7 | Minimum contributors for team aggregates? | k = 3 |
| Q8 | Is the repository layout standard? | Yes. Top-level `backend/`, `frontend/`, `infra/` and `docs/` folders, with self-contained service folders inside `backend/` (D12) |
| Q9 | NAT Gateway cost? | The assignment deployment uses Internet Gateway egress. The NAT Gateway stays as the production target (D13) |
| Q10 | How does `challenge-processor` get enrollments without VPC access? | From its own projection built from `ChallengeJoined` events (D14) |
