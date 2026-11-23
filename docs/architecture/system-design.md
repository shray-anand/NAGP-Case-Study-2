# TeamPulse System Design

**Status:** Accepted v1.0 · **Date:** 2026-11-23 · **Governed by:** [constitution](../../.specify/memory/constitution.md)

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

  subgraph ecs["ECS Fargate (private app subnets)"]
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
  chproc -->|"read rules + enrollments"| rds
```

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
| Challenge | Challenges, enrollment, leaderboards, badge rules | `challenge` (+ outbox) | `challenge-progress`, `challenge-badges` | `challenge-processor` | `/api/challenges/*` |
| Insight | Individual analytics, team aggregates | – | `insight-user-daily`, `insight-team-daily` | `analytics-aggregator` | `/api/insights/*` |
| Notification | Reminders and milestone messages, delivered as structured log entries | – | `notification-reminders` | – | none (no public API) |

The `challenge-processor` Lambda reads challenge definitions and enrollments from the
`challenge` database through a **read-only** DB user, so it runs inside the VPC. The other two
Lambdas touch only DynamoDB and EventBridge, so they run outside the VPC.

## 4. Communication

### 4.1 Browser to services (north-south)

| Path | CloudFront behavior | Target |
|---|---|---|
| `/*` | S3 origin (private bucket, Origin Access Control). A CloudFront Function rewrites SPA routes to `index.html` | SvelteKit static build |
| `/api/<service>/*` | ALB origin, caching disabled, forwards `Authorization` and the query string | ALB listener rule → service target group |

- **Same origin:** the browser sees one origin (`https://<id>.cloudfront.net`), so CORS isn't
  needed.
- **Path prefixes:** the ALB doesn't strip them. Each service serves under its own prefix,
  set through configuration by BuildingBlocks.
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
| `ChallengeJoined` | challenge | challengeId, userId, teamId | Notification |
| `ChallengeProgressUpdated` | challenge (Lambda) | challengeId, teamId, score, percentComplete | Notification |
| `BadgeAwarded` | challenge (Lambda) | userId, badgeId | Notification |
| `ReminderDue` | scheduled rule | date | Notification |

**Payload rules:**
- Events carry IDs and categorical fields only. Free text such as habit names or notes never
  appears in an event (Principle I; see the constitution follow-up in section 12).
- `previousStatus` is set when an entry's status changes (for example missed → done), so
  aggregators can reverse the old count.

**Delivery:**
- **Lambda targets:** asynchronous invoke with a retry policy and an SQS dead-letter queue.
- **Notification:** consumes its SQS queue, which also has a dead-letter queue.
- **Idempotency:** consumers record each `eventId` with a conditional write and a TTL. Counter
  updates and the marker are written in one `TransactWriteItems` call, so a redelivered event
  is a no-op (Principle IV).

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
  W->>T: POST /api/tracking/activities (JWT)
  T->>H: GET /api/habits/{id} (forwarded JWT)
  H-->>T: owner, activityType
  T->>DB: insert entry + outbox row (one transaction)
  T-->>W: 201 Created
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
| Team aggregates (Insight) | Team members, the team's manager, admins | Insight. Suppressed when there are fewer than **k = 3** distinct contributors |
| Challenge leaderboards | All participants | Challenge. **Team-level scores only** ("team competitions"), no individual ranking |
| Notification log entries | Operators only | A dedicated log group (AWS) or Loki label (local). Entries are keyed by opaque user ID and contain only categorical content |

**Secrets and config:**
- **Secrets Manager** holds per-service DB credentials, the challenge read-only DB user and
  the JWT private key.
- **Plain environment variables** hold non-secret config, including the JWT public key and
  service URLs.
- **Locally**, an uncommitted `.env` takes the place of Secrets Manager. A `.env.example` is
  committed.

**In transit:**
- Browser to CloudFront uses TLS.
- RDS enforces TLS (`rds.force_ssl`).
- AWS SDK calls use HTTPS.
- CloudFront to ALB is plain HTTP, because there's no custom domain. See D3 for the
  mitigations.

## 6. Observability

| Concern | Local (Docker Compose) | AWS |
|---|---|---|
| Logs | Services write JSON to stdout and export OTLP to the OTel Collector, which forwards to **Loki**. View in **Grafana** | stdout → `awslogs` driver → CloudWatch Logs (7-day retention) |
| Traces | OTLP → OTel Collector → **Jaeger** | Not deployed. Every log entry carries the trace ID, so a request can be followed in CloudWatch Logs Insights |
| Metrics and alarms | – | CloudWatch: built-in ALB, SQS, Lambda and ECS metrics, plus log metric filters |
| Notifications | Log entries in Loki | Log entries in CloudWatch Logs (D7) |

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
| Dead-letter queue not empty | Visible messages on any DLQ |
| Lambda errors | `Errors` |
| Service restarts | ECS task-stopped events, via an EventBridge rule and a metric |

There is one dashboard covering all of these.

## 7. Shared building blocks (DRY without coupling)

**`TeamPulse.BuildingBlocks`** is a .NET class library referenced as a project by every
service. A service wires everything with `builder.AddTeamPulseDefaults()` and
`app.UseTeamPulseDefaults()`. It contains:
- JWT bearer validation and authorization policies (`employee`, `manager`, `admin`)
- Correlation-ID and `traceparent` middleware
- Global exception handling that returns ProblemDetails
- Structured JSON logging and OpenTelemetry tracing and logging (OTLP exporter switched on by
  config)
- Health checks
- OpenAPI setup
- Path-prefix configuration
- Typed options binding
- The outbox and EventBridge publisher, including the event envelope

**Rules for the library:**
- Cross-cutting plumbing only.
- No domain types, shared entities, base repositories or shared request/response classes.
  Services are coupled only through contracts (Principle III).
- Code moves into the library only when a second service needs it.

**`src/lambdas/shared`** is a small Node module bundled into each Lambda. It provides envelope
parsing, the idempotency helper, a JSON logger and the event publisher.

**`src/ui-components`** is the Stencil library. Design tokens are CSS custom properties
defined here once.

## 8. Frontend

- **App:** SvelteKit with Svelte 5 runes and `adapter-static`.
- **Routes:**
  - `/` dashboard
  - `/habits`
  - `/challenges`
  - `/analytics`
  - `/admin`
  - `/manager` (team aggregates)
- **Navigation:** filtered by role. This is a convenience; access is enforced by the APIs.
- **Components:** the Stencil library provides leaderboard tables, progress rings, progress
  cards and trend charts as custom elements, consumed by the app. npm workspaces link the two.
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
| Secrets Manager | `.env` |
| CloudWatch Logs / tracing | OTel Collector → Loki and Jaeger, viewed in Grafana |

**How `event-dispatcher` works:**
- It implements EventBridge's `PutEvents` API.
- It routes events using `contracts/events/routing.json`.
- It invokes the Lambda handlers in-process, with EventBridge-shaped events.
- It forwards to ElasticMQ queues and emits `ReminderDue` on the schedule.

Services and Lambdas reach the stand-ins by overriding the AWS SDK endpoint through
configuration.

### 9.2 AWS

```mermaid
flowchart TB
  internet(("Internet")) -->|HTTPS| cf["CloudFront (*.cloudfront.net certificate)"]
  cf --> s3[("S3 bucket: private, OAC")]
  subgraph vpc["VPC 10.0.0.0/16, 2 AZs"]
    subgraph pub["Public subnets"]
      alb["ALB :80"]
      nat["NAT gateway (1 AZ)"]
    end
    subgraph appnet["Private app subnets"]
      svc["ECS Fargate services + Service Connect"]
      vl["λ challenge-processor"]
    end
    subgraph datanet["Private data subnets (no internet route)"]
      rds[("RDS PostgreSQL")]
    end
    gwe["Gateway endpoints: S3, DynamoDB"]
  end
  cf -->|"HTTP + X-Origin-Verify header"| alb
  alb --> svc
  svc --> rds
  vl --> rds
  svc -->|"ECR, Secrets Manager, EventBridge, CloudWatch"| nat
  svc --> gwe
```

**Security groups:**

| Security group | Inbound | Attached to |
|---|---|---|
| `alb-sg` | TCP 80 from the CloudFront origin-facing managed prefix list | ALB |
| `svc-sg` | TCP 8080 from `alb-sg`, and from `svc-sg` (Service Connect) | ECS tasks |
| `lambda-sg` | none | `challenge-processor` |
| `db-sg` | TCP 5432 from `svc-sg` and `lambda-sg` | RDS |

**Network ACLs:** the data subnets' NACL allows only 5432 inbound from the app subnet CIDRs,
plus ephemeral return traffic. The public and app subnets keep default NACLs, and security
groups do the fine-grained work there.

**IAM (least privilege):**
- Each ECS service has its own **execution role**: pull from ECR, write logs, read *its own*
  secrets.
- Each ECS service has its own **task role**:

| Task role | Permissions |
|---|---|
| Identity | No AWS permissions |
| Habit | `events:PutEvents` on the bus |
| Event Tracking | `events:PutEvents` + read `tracking-streaks` |
| Challenge | `events:PutEvents` + read its progress and badge tables |
| Insight | Read `insight-*` |
| Notification | Consume its SQS queue + read/write `notification-reminders` |

- Each Lambda has its own role covering only its tables, `events:PutEvents`, and (for
  `challenge-processor`) VPC access plus its read-only DB secret.

**Compute and data:**
- **ECS Fargate:** desired count 1 per service, with target-tracking auto scaling up to a
  maximum of 2 on CPU and ALB requests per target.
- **ECR:** one repository per service, scan on push, and a lifecycle policy that keeps the last
  3 images.
- **RDS:** PostgreSQL `db.t4g.micro`, single-AZ, encrypted.
- **DynamoDB:** provisioned at low capacity to stay within the free tier.

### 9.3 Cost on an AWS free-tier account

Several required pieces are **not free**, even on the free tier. Approximate us-east-1 prices
(check current pricing):

| Resource | Approx. cost |
|---|---|
| NAT gateway | ~$0.045/h + data |
| ALB | ~$0.0225/h + LCUs |
| 6 Fargate tasks (0.25 vCPU / 0.5 GB) | ~$0.075/h |
| Public IPv4 addresses | $0.005/h each |
| **Total running 24/7** | **~$4–5/day** |

- **Credit-based Free Plan** (accounts created on or after 15 July 2025): this comes out of
  the $100–200 credits.
- **Legacy 12-month free tier:** it's billed.

**Policy:** deploy for testing and for the demo recording, then destroy the stack. This is
the main reason for IaC (D6).

## 10. Repository layout

```text
compose.yaml                  local stack entry point
contracts/
  openapi/<service>.yaml      canonical API contracts (API docs deliverable)
  events/*.schema.json        event schemas
  events/routing.json         rules shared by CDK and event-dispatcher
src/
  building-blocks/            TeamPulse.BuildingBlocks (.NET)
  services/<service>/         one ASP.NET Core service each (+ tests)
  lambdas/                    Node.js: streak-processor, challenge-processor,
                              analytics-aggregator, shared/
  web/                        SvelteKit app
  ui-components/              Stencil library + design tokens
local/                        nginx, postgres init, event-dispatcher,
                              otel-collector, grafana provisioning
infra/                        AWS CDK app (TypeScript)
docs/                         requirements, architecture
specs/                        Spec Kit feature specs
```

Feature plans update the canonical files in `contracts/`. A `specs/NNN-*/contracts/` folder
can reference those files instead of copying them.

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
| D3 | **HTTPS through CloudFront's default certificate**, with no custom domain. CloudFront fronts both S3 and the ALB. The ALB is reachable only from the CloudFront prefix list and must see a secret `X-Origin-Verify` header | Accepted | ACM on the ALB needs a domain. CloudFront VPC origins with an internal ALB would contradict the case study's "ALB in public subnets". **Trade-off:** the CloudFront-to-ALB hop is HTTP |
| D4 | **Local event stand-ins = custom `event-dispatcher` (speaks the EventBridge `PutEvents` API) + DynamoDB Local + ElasticMQ (speaks the SQS API)**. Services and Lambdas run the same AWS SDK code locally and in AWS; only endpoints change | Accepted | **RabbitMQ:** a real broker with a good UI, but EventBridge and SQS are mandatory in AWS. Every publisher and consumer, in .NET and Node, would need a second transport adapter, and the AWS path would first run at deployment. **LocalStack:** since 2026.03 it requires an account auth token, so every grader would need a LocalStack account, and pinning an old community image is unsupported. **Floci / LocalEmu:** young third-party projects. **Real AWS for local dev:** breaks Principle V |
| D5 | **JWT: RS256, public key distributed through config**, no JWKS fetch, no refresh tokens | Accepted | JWKS discovery: a runtime dependency on Identity. HS256 shared secret: every service could mint tokens |
| D6 | **IaC = AWS CDK (TypeScript)**, split into stacks: network, data, eventing, services, frontend. Lets the stack be deployed for testing and the demo, then destroyed to save free-tier credits | Accepted | Console only: slow and error-prone to rebuild about 50 resources after every teardown, and IAM least privilege is hard to get right by hand. Terraform: a new language with no extra benefit here |
| D7 | **Notifications are delivered as structured log entries** (CloudWatch in AWS, Loki locally) | Accepted | SES email and in-app inbox: not needed for the assignment |
| D8 | **Observability = OpenTelemetry → Jaeger + Loki + Grafana locally, CloudWatch in AWS.** Jaeger is not deployed to AWS | Accepted | X-Ray / ADOT sidecars: extra cost and setup that the case study doesn't require |
| D9 | **Lambdas belong to one service** and touch only its stores. Only `challenge-processor` runs in the VPC | Accepted | Lambdas as shared workers: breaks data ownership (Principle II) |
| D10 | **Transactional outbox** for every event publisher, implemented in BuildingBlocks | Accepted | Publishing after commit: an event is lost if the process dies in between |
| D11 | **Shared `BuildingBlocks` library** for cross-cutting plumbing only | Accepted | NuGet package: unnecessary in a single repo |

The constitution was amended to v1.2.0 to match this design: event payload and notification
log rules in Principle I, Lambda ownership in Principle II, and CDK in the platform
constraints.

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
