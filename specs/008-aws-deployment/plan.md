# Implementation Plan: AWS Deployment

**Branch**: `008-aws-deployment` | **Date**: 2026-12-05 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/008-aws-deployment/spec.md`

## Summary

This slice deploys the finished system to AWS with a CDK app in `infra/aws/`, and takes it away
again. The services, Lambdas and worker don't change; only their configuration does (Principle V).

| Part | What it delivers |
|---|---|
| **The CDK app** | Seven stacks (`Registry`, `Network`, `Data`, `Eventing`, `Services`, `Frontend`, `Monitoring`), environment-agnostic so CI synthesizes them without credentials, TypeScript run by Node's type stripping like the rest of the Node code (new decision **D30**, revising D6; research R1, R2) |
| **Deploy and destroy** | `npm run deploy`: repositories first, then `linux/arm64` images tagged by commit, the frontend build, then every stack. `npm run destroy` plus a leftovers report that proves the account is empty (R2, R13) |
| **Network** | Section 9.2's VPC, subnet plan, NACLs, security groups and gateway endpoints, with the D13 variant switched by `-c egress=`. The CloudFront prefix list is looked up at deploy time (R4) |
| **Edge** | A private bucket behind CloudFront with OAC, a CloudFront Function for app routes, `/api/*` to the ALB uncached with the secret origin header, and an ALB that admits only that header and those paths (D3, R5) |
| **Compute** | Six Fargate services on ARM64 (new decision **D34**), with circuit-breaker rollback, scaling 1–2, and Service Connect for the one Habit call (R3, R6) |
| **Data** | RDS PostgreSQL 18.6 with forced TLS; a one-off `db-bootstrap` task, run by a custom resource, that creates each service's database and user (new decision **D31**); the five tables read from `tables.json`, on demand (new decision **D33**) (R7, R9) |
| **Secrets** | Every secret generated in the account and injected as an ECS secret; the RSA signing key made by a custom resource that publishes only the public key (new decision **D32**, R8) |
| **Eventing** | The bus, one rule per `routing.json` entry, the scheduled rule from `schedules.json`, the three Lambdas bundled by esbuild from their workspaces, and the queues as `elasticmq.conf` declares them (R10) |
| **Least privilege** | Execution and task roles per service and one role per Lambda, exactly section 9.2's table, checked by a test (R11) |
| **Observability** | 7-day log groups, the dedicated notification group, metric filters, the task-stop rule, ten alarms (the free tier's limit), one dashboard and a saved correlation query (R12) |
| **Verification** | Assertion tests and two-variant synthesis in CI with no credentials; `npm run verify` runs a new named-only smoke check, `cloud`, against the deployment; `npm run reminders` triggers a reminder run (R14, R15) |
| **Code organization** | One folder per microservice with one file per AWS piece, the shared infrastructure one AWS service per file, building blocks shared by all, a typed dependency list per service, concise comments with requirement and decision references, stacks that only compose (FR-050 to FR-053, R18) |
| **Documentation** | `docs/deployment/aws.md`, a screenshot checklist, a README section, the updated diagram and CLAUDE.md (R16) |

## Technical Context

**Language/Version**: TypeScript 6 on Node.js 26.13.1 with type stripping, for the CDK app, its
scripts, custom-resource handlers and tests. Bash (`sh`) for the database bootstrap script. No change
to C#. One-line change to the six service Dockerfiles (`--platform=$BUILDPLATFORM`, R3), and the app's
`vite.config.ts` takes its version name from `TEAMPULSE_VERSION` when set (R2 step 4, FR-005).

**Primary Dependencies** (research R1): `aws-cdk-lib` 2.278.0, `constructs` 10.8.1, `aws-cdk`
(CLI) 2.1149.0, `esbuild` 0.28.2, and AWS SDK v3 clients at the repository's 3.1169.0
(`client-cloudformation`, `client-secrets-manager`, `client-ecs`, `client-ec2`, `client-ecr`,
`client-sqs`, `client-resource-groups-tagging-api` in `@teampulse/aws`;
`client-cloudwatch-logs` there and in `@teampulse/smoke`). `testcontainers` 12.2.1 (already pinned)
for the bootstrap script test. AWS targets: Lambda `nodejs26.x` (GA 2026-11-20), RDS PostgreSQL
18.6 on `db.t4g.micro`, Fargate platform `LATEST` on ARM64.

**Storage**: created, not designed, here. RDS hosts the four existing service databases; DynamoDB
holds the five existing tables exactly as `infra/local/dynamodb/tables.json` defines them; S3 holds
the static build. No schema or item format changes.

**Testing**:
- **`@teampulse/aws` (`node --test`):** assertion tests on the synthesized app for both network
  variants (network, edge, data, eventing, IAM, secrets, monitoring, tags, removal policies); the
  bootstrap script against a Postgres 18.6 container run twice; the reminder message against the
  scheduled rule's transformer (R14).
- **Per service (FR-053):** each service and Lambda built alone in a test stack with stand-in
  resources; a doc-comment check over every source file (FR-052, R18).
- **CI:** the existing Node job runs lint and tests; one step synthesizes both variants (proves the
  Lambdas bundle). No credentials.
- **Smoke:** the named-only `cloud` check, run by `npm run verify` against a deployment
  ([contracts/cloud-verification.md](contracts/cloud-verification.md)).
- **Local regression:** `docker compose up --build` and `smoke all` after the Dockerfile change.

**Target Platform**: one AWS account and region (deployed in `ap-south-1`); ECS Fargate (ARM64), Lambda
(ARM64), RDS, DynamoDB, EventBridge, SQS, S3, CloudFront, Secrets Manager, CloudWatch.

**Project Type**: an infrastructure-as-code workspace with deployment scripts, inside the existing
monorepo, plus small changes to the smoke harness, the Dockerfiles, the app's Vite configuration, CI and
documentation.

**Performance Goals**:
- A deployment from an empty account in under 60 minutes; RDS creation dominates (SC-001).
- Streak, progress and analytics visible within 10 s of a log, notification entries within 30 s
  (SC-003), with Lambdas at 256 MB and on-demand tables (no throttling).
- Page loads and API calls under 2 s at p95 from the deployer's browser (SC-004).
- Each alarm in ALARM within 10 minutes of its condition (SC-007).

**Constraints**:
- **Cost:** about $3.3–3.8 a day for the assignment variant; deploy, demo, destroy (R17, SC-009).
- **Free tier:** at most 10 alarm metrics (exactly 10); no Container Insights; no interface
  endpoints; no NAT Gateway in the deployed variant.
- **No secret in the repository, images, templates, `cdk.out`, outputs or plain environment
  variables** (FR-032).
- **Parity:** the same images, the same Lambda code, and the same routing, schedules and tables
  files as Compose; configuration only.
- **Credential-free synthesis:** no synthesis-time lookups (R2, R4).
- **New accounts:** Lambda concurrency 10, so no reserved concurrency; CloudFront may need account
  verification (R16).

**Scale/Scope**: 7 stacks, 6 ECR repositories, 6 ECS services and 1 one-off task, 3 Lambdas, 17
EventBridge rules (16 routed, 1 scheduled) plus the task-stop rule, 5 queues, 5 tables, 1 RDS
instance with 4 databases, 8 secrets, 10 alarms, 1 dashboard, about 160 CloudFormation resources.
6 deployer commands, 1 new smoke check.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | No API or event changes: the server-side checks deployed are the ones slices 3 to 8 tested, and the `cloud` check repeats the manager refusal against the deployment (Story 3). Notification entries go only to `/teampulse/notifications`, which no role can read (R11, R12). Operational logs keep their redaction; the saved query and the cloud check print identifiers only |
| **II. Service Autonomy** | PASS | Six services, six images, six repositories, six task roles. Each database has its own user, which can connect only to its own database (the bootstrap revokes `PUBLIC`). Each task role reaches only its own tables, queues and log group; each Lambda only its service's tables (D9). `db-bootstrap` and the custom-resource handlers are infrastructure, not services, and hold no business logic |
| **III. Contract-First** | PASS | No contract changes. The CDK reads `routing.json` and `schedules.json` instead of copying them, and tests prove rule-for-rule equality. The ALB's path prefixes are tested against the services' prefixes |
| **IV. Event-Driven Processing** | PASS | The deployed flow is RDS → outbox → EventBridge → Lambda → DynamoDB → SQS → worker, with D22's retries and dead-letter queues configured as the consumers expect. Idempotency is unchanged; on-demand capacity removes throttling as a source of redelivery storms |
| **V. Local–Cloud Parity** | PASS | The same images (Dockerfiles change only to build natively for another architecture), the same Lambda code bundled from the same workspaces, the same routing, schedule and table files, and the configuration names of `compose.yaml`. Local and cloud differ only in configuration: no `*__ServiceUrl`, no OTLP endpoint, `Database__SslMode` defaulting to `Require`, the `cloudwatch` notification sink |
| **VI. Secure by Default** | PASS, with one justified exception | The exception is the CloudFront-to-ALB hop, which is plain HTTP (D3: with no custom domain the ALB can't hold a certificate). Viewers still use HTTPS only, and the hop is justified in Complexity Tracking. Secrets generated in the account and delivered as ECS secrets; nothing secret in templates (dynamic references for the origin header). Per-service execution and task roles exactly per section 9.2, plus listed wildcard exceptions for APIs without resource-level permissions. Only CloudFront and the ALB are public; the ALB admits only CloudFront's ranges with the origin header; tasks admit 8080 only from the ALB and each other, backed by the app NACL; RDS sits in data subnets with no internet route and forced TLS. The deployed variant is the IGW one, as Principle VI permits and D13 records |
| **VII. Observable Services** | PASS | stdout JSON to per-service log groups (7 days); correlation and trace IDs in every entry, with a saved query to follow one; `/health` used by the ALB and the ECS container checks; alarms for latency, API failures, authentication failures, queue depth, dead-letter queues, Lambda errors and restarts, on one dashboard |
| **Platform constraints** | PASS | AWS CDK in TypeScript (the constitution's IaC rule); the constitution's AWS target list, nothing outside it but CloudFront (already in D3) and SQS (already in D28). No new backend language: TypeScript here is infrastructure, like the dispatcher, and the custom-resource handlers are provisioning code, not event consumers |
| **Quality gates** | PASS (planned) | **Unit:** no new domain logic; the bootstrap script and the reminder message have tests. **Contract:** routing and schedule equality tests. **Authorization:** the manager refusal in the `cloud` check; IAM expectations test. **End to end:** Compose `smoke all` still passes; the `cloud` check runs the whole flow in AWS. **Docs:** the guide, the README section, the screenshot checklist, CLAUDE.md |

Nothing violates the constitution. The parts beyond the simplest design are justified under
Complexity Tracking.

**Re-check after Phase 1:** PASS.
- **Data model:** every secret has exactly one consumer besides `db-bootstrap`. The master password
  reaches only `db-bootstrap`. No role reads `/teampulse/notifications`.
- **Contracts:** no canonical contract changes. The deployer interface and the cloud check use only
  public endpoints and AWS APIs, and print no secret.
- **System design:** five decisions added or revised and four sections updated, all in this phase:
  - **D6 (revised):** seven stacks instead of five.
  - **D30:** the stack layout and the deployment order, with images pushed to per-service
    repositories by the deploy script.
  - **D31:** the per-service databases and users created by a one-off Fargate task, run by a
    custom resource.
  - **D32:** secrets generated in the account; the signing key pair by a custom resource that
    returns only the public key; the origin header as dynamic references.
  - **D33:** DynamoDB on demand, from `tables.json`.
  - **D34:** ARM64 for Fargate and Lambda, with `$BUILDPLATFORM` in the Dockerfiles.
  - **Section 9.2:** one route table per public subnet; DynamoDB on demand; ARM64.
  - **Section 9.3:** cost adjusted.
  - **Section 6:** the alarm table shows the ten alarms.
  - **Section 10:** the `infra/aws/` layout and `docs/deployment/`.
- **Code organization (re-check after the 2026-12-05 clarifications, R18):** per-service folders
  and typed dependency lists make Principle II's ownership and Principle VI's least privilege
  visible in the code: a service's files receive only its own tables, secrets and queues.
- **Spec:** aligned in this phase:
  - FR-025 says on demand;
  - the free-tier edge case is about on-demand cost;
  - SC-007 counts seven alarm kinds as ten alarms.

## Project Structure

### Documentation (this feature)

```text
specs/008-aws-deployment/
├── spec.md
├── plan.md               # this file
├── research.md           # Phase 0
├── data-model.md         # Phase 1
├── quickstart.md         # Phase 1
├── contracts/            # Phase 1
│   ├── README.md
│   ├── deployer-interface.md
│   └── cloud-verification.md
├── checklists/requirements.md
├── tasks.md              # Phase 2 (/speckit-tasks)
└── validation.md         # implementation: Part B results per quickstart row (no IDs, URLs or secrets)
```

### Source Code (repository root)

The tree shows only what this slice adds or changes. The CDK code follows research R18 (FR-050 to
FR-053): one folder per microservice, one file per AWS piece, one AWS service per shared file, narrow
dependency interfaces, and stacks that only compose.

```text
infra/aws/                                # NEW workspace @teampulse/aws
├── package.json                          # pins of R1; scripts synth, deploy, destroy, leftovers, verify, reminders, test, lint
├── tsconfig.json
├── cdk.json                              # "app": "node bin/teampulse.ts"; output cdk.out (git-ignored)
├── bin/teampulse.ts                      # composition root: settings, the seven stacks in D30 order, the tag
├── src/
│   ├── config/
│   │   ├── settings.ts                   # context values and their validation (data model 1)
│   │   ├── shared-files.ts               # reads routing.json, schedules.json, tables.json; queue values
│   │   └── names.ts                      # fixed names and the project tag (data model 3)
│   ├── building-blocks/                  # service-agnostic constructs (open/closed)
│   │   ├── fargate-service.ts            # task definition + Fargate service: ARM64, health check, awslogs, circuit breaker
│   │   ├── load-balancer-route.ts        # target group + listener rule with the origin-header condition
│   │   ├── service-scaling.ts            # 1–2 tasks on CPU, optionally requests per target
│   │   ├── consumer-function.ts          # NodejsFunction bundling, async invoke, DLQ, log group
│   │   └── teampulse-service.ts          # the TeamPulseService interface every service implements
│   ├── services/                         # one folder per microservice (FR-050)
│   │   ├── service-runtime.ts            # ServiceRuntime and PublicApiRoute (data model 13)
│   │   ├── identity/
│   │   │   ├── identity-service.ts       # composes the files below
│   │   │   ├── dependencies.ts           # IdentityDependencies (data model 13)
│   │   │   ├── container.ts              # image, environment, secrets (data model 6.1, 6.2)
│   │   │   ├── permissions.ts            # execution and task roles (data model 8)
│   │   │   ├── routing.ts                # /api/identity/* route
│   │   │   └── scaling.ts
│   │   ├── habit/                        # the same six files; container.ts adds the Service Connect server
│   │   ├── tracking/                     # the same six; Service Connect client; + streak-processor.ts
│   │   ├── challenge/                    # the same six; + challenge-processor.ts
│   │   ├── insight/                      # the same six; + analytics-aggregator.ts
│   │   └── notification/                 # notification-service.ts, dependencies.ts, container.ts,
│   │                                     # permissions.ts, scaling.ts, notification-log.ts (no route)
│   ├── platform/                         # shared infrastructure, one AWS service per file (FR-051)
│   │   ├── network/                      # vpc.ts, security-groups.ts, network-acls.ts,
│   │   │                                 # gateway-endpoints.ts, cloudfront-prefix-list.ts
│   │   ├── data/                         # database.ts, database-bootstrap.ts, dynamodb-tables.ts,
│   │   │                                 # secrets.ts, signing-key-pair.ts
│   │   ├── events/                       # event-bus.ts, routing-rules.ts, schedules.ts, queues.ts
│   │   ├── edge/                         # load-balancer.ts, static-site-bucket.ts, cloudfront.ts, spa-rewrite.js
│   │   ├── monitoring/                   # metric-filters.ts, task-stop-events.ts, alarms.ts,
│   │   │                                 # dashboard.ts, correlation-query.ts
│   │   ├── registry/repositories.ts
│   │   └── compute/cluster.ts            # cluster + Service Connect namespace
│   ├── stacks/                           # composition only, no resource logic (D30)
│   │   ├── registry-stack.ts, network-stack.ts, data-stack.ts, eventing-stack.ts,
│   │   └── services-stack.ts, frontend-stack.ts, monitoring-stack.ts
│   └── handlers/                         # custom-resource Lambda code (outside the VPC)
│       ├── database-bootstrap.ts         # onEvent (RunTask), isComplete (DescribeTasks)
│       └── signing-key-pair.ts
├── db-bootstrap/bootstrap.sh             # idempotent per-service role and database creation
├── scripts/
│   ├── deploy.ts, destroy.ts, leftovers.ts, verify.ts, reminders.ts
│   ├── images.ts                         # buildx build and push, tag existence checks
│   └── aws.ts                            # credential and bootstrap checks, stack outputs
└── test/
    ├── services/                         # one per service and Lambda, built alone with stand-ins (FR-053)
    │   ├── identity.test.ts, habit.test.ts, tracking.test.ts, challenge.test.ts,
    │   ├── insight.test.ts, notification.test.ts
    │   └── consumers.test.ts
    ├── platform/                         # network.test.ts, data.test.ts, events.test.ts, edge.test.ts,
    │                                     # monitoring.test.ts, spa-rewrite.test.ts
    ├── app/                              # whole-app checks: iam.test.ts, secrets.test.ts, hygiene.test.ts,
    │                                     # routing-parity.test.ts, variants.test.ts
    ├── settings.test.ts, shared-files.test.ts
    ├── doc-comments.test.ts              # header and TSDoc comments present (FR-052)
    ├── db-bootstrap.test.ts              # Postgres 18.6 container, run twice
    ├── reminder-message.test.ts
    ├── helpers.ts                        # synthesize the app; a stand-in stack for one service
    └── fixtures/frontend-build/200.html

backend/services/*/Dockerfile             # SDK stage: FROM --platform=$BUILDPLATFORM (R3)
frontend/web/vite.config.ts               # version name from TEAMPULSE_VERSION when set (R2, FR-005)

infra/local/smoke/
├── package.json                          # + @aws-sdk/client-cloudwatch-logs 3.1169.0
└── src/
    ├── identity-client.ts                # INITIAL_ADMIN_PASSWORD from the environment when set
    ├── cloud-logs.ts                     # NEW: notification entries from CloudWatch Logs
    ├── registry.ts                       # + cloud (named only)
    └── checks/cloud.ts                   # NEW

package.json                              # + infra/aws workspace
.gitignore                                # + infra/aws/cdk.out
.github/workflows/ci.yml                  # + synthesize both variants
docs/deployment/aws.md                    # NEW: the deployment guide
docs/deployment/screenshots/README.md     # NEW: the screenshot checklist
docs/architecture/system-design.md        # D6 revised, D30–D34, sections 6, 9.2, 9.3, 10 (Phase 1, done)
docs/architecture/aws-architecture.drawio # two public route tables, stack boundaries
README.md                                 # Cloud deployment section
CLAUDE.md                                 # slice 9 status, commands, versions, the CDK code conventions
```

**Structure Decision**: the CDK app is the `infra/aws/` workspace that system design section 10
reserved for it, organized by research R18.
- **Where to look:**
  - What a microservice gets in AWS: `src/services/<service>/`.
  - What everyone shares: `src/platform/<area>/`.
  - What is deployed together: `src/stacks/`.
- **Deployment units vs code organization:** stacks are the units (D30); folders are the code. The
  `Services` stack instantiates the six service classes; the `Eventing` stack instantiates the three
  Lambda classes from their services' folders.
- **The shared files** (`contracts/events/routing.json`, `schedules.json`,
  `infra/local/dynamodb/tables.json`) are read in one module, `config/shared-files.ts`, as the
  dispatcher reads them.
- **The cloud check** lives with the other smoke checks, so every API client exists once. The
  scripts that need AWS APIs live in the CDK workspace.
- **Conventions for CLAUDE.md:** the folder rules, the dependency interfaces and the comment rule of
  R18 are added to CLAUDE.md as "CDK conventions", next to the C# conventions.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| Two stacks beyond D6's five, `Registry` and `Monitoring` (R2, D30) | Images must be in their repositories before services start (first deployment from an empty account, SC-001); the alarms read every stack | Repositories in `Services` fail the first deployment; the CDK's asset repository has no per-service scanning or lifecycle (FR-020) |
| A one-off `db-bootstrap` task with a polling custom resource (R7, D31) | FR-024: per-service databases and users before services start, with no manual step, and the master password seen by one task only | Init containers spread the master password over four tasks; a VPC Lambda has no egress in the IGW variant; RDS for PostgreSQL has no Data API |
| A custom resource for the signing key pair (R8, D32) | Secrets Manager can't generate key pairs; the private key must never leave the account (FR-032) | Generating it on the deployer's machine puts the key on disk and in the shell history |
| Deploy-time prefix-list lookup (R4) | `alb-sg` must admit only CloudFront in any region, with credential-free synthesis (FR-044) | A synthesis-time lookup needs credentials in CI; a hard-coded ID is wrong in other regions |
| The `cloud` smoke check and `verify` script (R15) | FR-045 and the spec's stories need proof against a real deployment | Manual clicking can't repeat the 10 s and 30 s timings or the probes reliably across two deploy cycles (SC-010) |
| A leftovers report (R13) | SC-008: prove the account is empty after teardown | `cdk destroy` alone misses the provider functions' log groups and anything created outside the stacks |
| Plain HTTP from CloudFront to the ALB, against Principle VI's "all public traffic uses HTTPS/TLS" (R5, D3) | The deployment has no custom domain, and ACM issues a certificate for the ALB only for a domain the account controls. Every viewer connection is HTTPS, terminated by CloudFront's default certificate. The ALB admits only CloudFront's origin-facing prefix list and only requests carrying the secret `X-Origin-Verify` header, so nothing else can reach it, encrypted or not | A custom domain adds a registration cost and a DNS dependency that every grader would need. CloudFront VPC origins with an internal ALB contradict the case study's "ALB in public subnets". An HTTPS listener with a self-signed certificate is refused by CloudFront, which verifies origin certificates. The production answer is a domain with an ACM certificate on the ALB and an HTTPS-only origin; the guide says so |
| Per-service folders, building blocks and dependency interfaces (R18) | FR-050 to FR-053: the owner asked for explanatory CDK following SOLID, with each service's AWS setup separate | One generic construct driven by a catalogue table is less code, but it splits each service's setup between the table and the generic code, which the owner rejected in clarification |
