<!--
Sync Impact Report
- Version change: 1.2.0 → 1.3.0 (MINOR)
- Modified principles: VI. Secure by Default (title unchanged). The single network bullet is
  split into four rules:
  - inbound traffic only from the load balancer or other services
  - data subnets with no internet route
  - the application tier's egress: a NAT Gateway in the production target, or a direct
    Internet Gateway route allowed for the assignment deployment
  - all public traffic stays on HTTPS/TLS
- Also in this unreleased amendment (2026-11-25, wording only): the secrets bullet in VI
  now allows locally generated, uncommitted secret files besides env files. This matches
  system design D15.
- Added sections: none
- Removed sections: none
- Templates requiring updates: none. The plan, spec and tasks templates read the
  constitution at runtime.
- Dependent docs:
  - ⚠ docs/architecture/system-design.md: sections 5, 9.1, 9.2 and 9.3 and the decision log
    (D9, new D13, D14 and D15), updated in the same change
  - ⚠ CLAUDE.md: AWS target architecture section, updated in the same change
- Deferred TODOs: none
-->
# TeamPulse Constitution

## Core Principles

### I. Privacy by Aggregation (NON-NEGOTIABLE)

- Personal wellness data, meaning an individual's habits, activities, streaks and individual
  analytics, MUST be readable only by that individual.
- Data a user marks as team-shared MUST be readable only by members of that team.
- Managers and admins MUST receive only aggregated, team-level data. No API may return
  another person's individual wellness records to a manager or admin role.
- Enforcement MUST happen server-side, in the service that owns the data, on every request.
  Hiding data in the UI is not a control.
- Team aggregates MUST be suppressed below a minimum group size so that a small team's
  aggregate cannot reveal an individual. The Insight Service spec sets the threshold.
- Logs, metrics and error messages MUST NOT contain wellness details or credentials. Opaque
  identifiers are permitted.
- Event payloads MAY carry identifiers and the categorical fields their consumers need, such
  as activity type, status, dates and counts. They MUST NOT carry free text such as habit
  names or notes.
- Notification delivery entries are the one exception for logs, because notifications are
  delivered as structured logs. They MUST be keyed by opaque user ID, contain only
  categorical content, and be written to a dedicated log group or label.

Rationale: The business goal is engagement without broad exposure of personal data. A leak
through any single endpoint defeats the product.

### II. Service Autonomy

- The system consists of exactly six backend services: Identity, Habit, Challenge, Event
  Tracking, Insight and Notification. Adding a service requires a constitution amendment.
- Each service owns its data store or schema. No service reads or writes another service's
  tables directly.
- Services interact only through their published HTTP APIs (synchronous) or published events
  (asynchronous).
- Each service MUST build into its own container image and be deployable independently.
- Each Lambda function belongs to exactly one service's boundary and MUST access only that
  service's data stores.
- Infrastructure containers are not services. These include the gateway proxy, the local
  event dispatcher and the telemetry collector.

Rationale: Clear ownership keeps the permission boundary from Principle I enforceable in
exactly one place per data type.

### III. Contract-First APIs and Events

- Every service's HTTP API MUST be described in an OpenAPI 3 document committed to the repo
  before or alongside its implementation.
- Every event published to the event bus MUST have a documented schema (source, detail-type
  and payload fields) committed to the repo.
- Implementations MUST match their contracts, verified by contract tests. A contract change
  is made in the contract first and then in the code.

Rationale: These contracts are the submission's API documentation, and they let services be
built in any order.

### IV. Event-Driven Processing

- Activity completions MUST be persisted by the Event Tracking Service to its relational
  store first, then published to the event bus.
- Streaks, badges, challenge progress and analytics aggregation MUST be computed by
  asynchronous event consumers, not inline in the request path.
- Event consumers MUST be idempotent. The bus delivers at least once, so a replayed event
  MUST NOT double-count a streak, badge or aggregate.
- Transactional data lives in the relational database (RDS). High-throughput event data and
  aggregated analytics live in DynamoDB.

Rationale: This mirrors the case study's required flow (RDS → EventBridge → Lambda →
DynamoDB) and keeps user-facing requests fast.

### V. Local–Cloud Parity

- The full system MUST run locally with a single `docker compose up`, with no AWS account.
- AWS-managed dependencies (RDS, DynamoDB, EventBridge, Lambda, Secrets Manager) MUST have
  local stand-ins. Switching between local and cloud MUST be done through configuration only,
  with no code changes.
- The same service container images MUST run under Docker Compose and on ECS.

Rationale: Local setup is a graded deliverable, and parity ensures that what is demonstrated
locally is what gets deployed.

### VI. Secure by Default

- Secrets MUST come from AWS Secrets Manager in the cloud. Locally, they come from
  uncommitted env files or from secret files generated on the developer's machine. Secrets
  MUST never be in source code, container images or committed config.
- Non-secret configuration MUST be injected through environment variables.
- The Identity Service issues authentication tokens. Every other service MUST validate the
  token and enforce role-based authorization on every non-public endpoint.
- Each service and each Lambda function MUST run under its own least-privilege IAM role.
- In AWS, only the Application Load Balancer and the S3-hosted frontend are publicly
  reachable, and all public traffic uses HTTPS/TLS.
- Services MUST accept inbound traffic only from the load balancer and, for
  service-to-service calls, from other services.
- Data stores MUST run in private data subnets with no route to or from the internet.
- Services run in a dedicated application subnet tier.
  - In the production target that tier is private and reaches the internet through a NAT
    Gateway.
  - To avoid the NAT Gateway's cost, the assignment deployment MAY instead give the tier a
    direct Internet Gateway route and public addresses.
  - The system design records which variant is deployed.

Rationale: These are the case study's security requirements. Building them in from the
first slice is cheaper than retrofitting them. Where services sit in the network is a cost
trade-off. What keeps them private is that they accept inbound traffic only from the load
balancer.

### VII. Observable Services

- Services and Lambdas MUST write structured JSON logs to stdout.
- A correlation ID MUST be propagated across HTTP calls and events.
- Every service MUST expose a health check endpoint for the ALB and ECS.
- Services MUST emit the signals needed for the CloudWatch alarms the case study requires:
  latency, API failures, authentication failures, queue depth and service restarts.

Rationale: The cloud deployment is demonstrated through CloudWatch dashboards and alarms,
which only work if services emit the right signals.

## Platform & Technology Constraints

- **Frontend**: a SvelteKit app using Svelte 5 runes only. No legacy stores-based reactivity
  and no `export let` props.
  - The app MUST build to static assets for S3 hosting, for example with `adapter-static`.
  - Reusable UI lives in a separate web component library built with Stencil.js, which the
    SvelteKit app consumes. Leaderboard tables, progress rings, progress cards and trend
    charts MUST be components in that library.
  - Design tokens MUST be defined once, in the Stencil library, and used by both the
    components and the app.
  - Role-based navigation is a usability feature only. Security is enforced server-side
    (Principle I).
- **Backend services**: all six services MUST use .NET (C#), with ASP.NET Core for their
  HTTP APIs.
- **Event consumers**: AWS Lambda functions MUST use Node.js.
- No other backend language may be introduced without an amendment. Exact versions and
  supporting libraries are chosen in the first feature plan that needs them and recorded in
  CLAUDE.md.
- **Infrastructure as code**: AWS infrastructure MUST be defined with AWS CDK (TypeScript).
- **System design**: `docs/architecture/system-design.md` is the binding system-level design.
  Feature specs and plans MUST follow it. A deviation requires updating its decision log
  first. Where it conflicts with this constitution, this constitution wins.
- **AWS target**: S3 (frontend), ALB, ECS with Auto Scaling, ECR, RDS, DynamoDB, EventBridge,
  Lambda, Secrets Manager, IAM, CloudWatch, and a VPC with public, application and data
  tiers.
- **Scope**: The case study PDF (`docs/requirements/`) defines scope. The Recommendation
  service mentioned in `submission.txt` is out of scope.

## Development Workflow & Quality Gates

- Work proceeds in vertical slices through the Spec Kit flow: specify, optionally clarify,
  plan, tasks, implement. Every plan MUST pass the Constitution Check before research and
  again after design.
- A slice is complete only when all of the following hold:
  1. Unit tests cover its domain logic, including streak, badge and aggregation rules.
  2. Contract tests pass against its OpenAPI and event schemas.
  3. Authorization tests prove Principle I. For example, a manager token MUST be rejected
     when requesting an individual's records.
  4. The slice runs end to end under Docker Compose.
  5. The README and API docs reflect the change.
- Choose the simplest design that meets the case study. Anything beyond it MUST be justified
  in the plan's Complexity Tracking table.

## Governance

- This constitution overrides other project practices. If a plan or implementation conflicts
  with it, the conflict MUST be justified in Complexity Tracking, or the constitution MUST be
  amended first.
- Amendments are made through `/speckit-constitution`, with a Sync Impact Report and a
  semantic version bump:
  - MAJOR: a principle is removed or redefined.
  - MINOR: a principle or section is added or materially expanded.
  - PATCH: wording or clarification only.
- Runtime development guidance (commands, stack and conventions) lives in `CLAUDE.md`. If it
  conflicts with this constitution, this constitution wins.

**Version**: 1.3.0 | **Ratified**: 2026-11-23 | **Last Amended**: 2026-11-25
