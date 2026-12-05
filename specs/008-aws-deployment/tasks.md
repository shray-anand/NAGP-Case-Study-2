---

description: "Task list for the AWS Deployment slice"
---

# Tasks: AWS Deployment

**Input**: design documents in `specs/008-aws-deployment/`: [plan.md](plan.md), [spec.md](spec.md),
[research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) and
[quickstart.md](quickstart.md). The system design's decisions D30–D34 and its sections 6, 9.2, 9.3
and 10 were updated in the plan phase. No canonical contract in `contracts/` changes; the CDK reads
`contracts/events/routing.json`, `contracts/events/schedules.json` and
`infra/local/dynamodb/tables.json` as they are (contracts/README.md).

**Code organization** (spec FR-050 to FR-053, research R18): one folder per microservice under
`src/services/<service>/` with one file per AWS piece; shared infrastructure under
`src/platform/<area>/`, one AWS service per file; service-agnostic constructs in
`src/building-blocks/`; stacks in `src/stacks/` only compose. Each service and Lambda declares a typed
dependency list (`data-model.md` §13) and receives nothing else. Every file starts with a one- or
two-line header comment, and every export has a one- or two-line TSDoc comment citing the requirement
or decision it implements (FR-052); `test/doc-comments.test.ts` (T011) enforces their presence from
Phase 2 on.

**Tests**: included, because the spec requires them (FR-043 to FR-045, FR-053, SC-011) and the
constitution's quality gates need contract and authorization checks. Within each phase, write the
test tasks first and confirm they fail until the implementation lands. Part A of
[quickstart.md](quickstart.md) runs without AWS; Part B needs an account and costs money, so its
tasks come last in each story and record their results in `specs/008-aws-deployment/validation.md`
(date, commit, variant, durations, pass or fail per quickstart row; never an account ID, URL or
secret).

**Organization**: tasks are grouped by user story (US1–US7 in spec.md), in priority order: US1, US2
(P1), US3 (P2), US4, US5, US7 (P3), US6 (P4). The stories build one deployment, so later stories add
platform pieces or tighten earlier ones; each phase ends with a checkpoint that can be tested on its
own.

**Field rules**: `data-model.md` is the canonical source for every setting, name, subnet, rule,
secret, environment variable, permission, queue, table, alarm, custom resource and dependency list.
Tasks cite it as `data-model.md` §N with the row or column (for example §6.1 Tracking column, §8
Notification task row, §13 Insight row) instead of repeating values. Research items are cited as
R1–R18.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US7 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure:

- **CDK workspace:** `infra/aws/` (`@teampulse/aws`), called `aws/` below
- **A service folder:** `aws/src/services/<service>/`, with `<service>` one of `identity`, `habit`,
  `tracking`, `challenge`, `insight`, `notification`
- **Smoke checks:** `infra/local/smoke/src/`, called `smoke/` below

Run npm commands from the repository root. Node code is TypeScript run by Node's type stripping:
erasable syntax only (no enums, no parameter properties), explicit `.ts` import extensions, CDK
classes imported from submodule paths (`aws-cdk-lib/aws-ec2`), `aws-cdk-lib` itself only for core
classes (R1). Service files and building blocks depend on CDK interfaces (`ITable`, `ISecret`,
`IEventBus`, `IQueue`, `IRepository`, `ICluster`), never on stack classes (R18). Tests use
`node --test` and `aws-cdk-lib/assertions`. Pin every new package exactly (no `^`); every AWS SDK
client is 3.1169.0 (R1). The bootstrap script test needs Docker (CLAUDE.md describes `DOCKER_HOST`
for the Windows machine; on macOS Docker Desktop needs nothing).

Never commit `infra/aws/cdk.out`, a secret value, an account ID or a deployment URL. Commit only when
the user asks; commit messages carry no attribution lines.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: the workspace exists and runs under Node's type stripping, the images build for ARM64,
and the CDK conventions are written down before any CDK code.

- [X] T001 Create `aws/package.json` (`@teampulse/aws`, private, `"type": "module"`) with exact pins from R1: dependencies `aws-cdk-lib` 2.278.0, `constructs` 10.8.1; development dependencies `aws-cdk` 2.1149.0, `esbuild` 0.28.2, `@types/node` 26.6.6, `testcontainers` 12.2.1, and the SDK clients `@aws-sdk/client-cloudformation`, `client-secrets-manager`, `client-ecs`, `client-ec2`, `client-ecr`, `client-sqs`, `client-cloudwatch-logs`, `client-resource-groups-tagging-api` at 3.1169.0. Scripts: `synth`, `deploy`, `destroy`, `leftovers`, `verify`, `reminders` (contracts/deployer-interface.md), `test` (`node --test "test/**/*.test.ts"`), `lint` (`tsc --noEmit -p tsconfig.json`)
- [X] T002 [P] Create `aws/tsconfig.json` extending `../../tsconfig.base.json` (include `bin`, `src`, `scripts`, `test`) and `aws/cdk.json` with `"app": "node bin/teampulse.ts"`, `"output": "cdk.out"` and the feature flags that `cdk init` 2.278.0 writes for a new app (copy them from a scratch `npx cdk init app --language typescript` in the scratchpad, not the repository)
- [X] T003 [P] Add `infra/aws` to the workspaces in the root `package.json`, add `infra/aws/cdk.out/` to `.gitignore`, then run `npm install` to update `package-lock.json`
- [X] T004 Prove the R1 runtime choice: `aws/bin/teampulse.ts` creating an `App` with one empty `Stack`, then `npm run synth -w @teampulse/aws` succeeds. If named imports from `aws-cdk-lib` submodules fail under ESM, switch the workspace to `"type": "commonjs"` as R1 says, and record the outcome in research.md R1
- [X] T005 [P] Change the SDK stage of each service Dockerfile to `FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build` (R3, D34) in `backend/services/identity/Dockerfile`, `habit/Dockerfile`, `tracking/Dockerfile`, `challenge/Dockerfile`, `insight/Dockerfile` and `notification/Dockerfile`
- [X] T006 Check that the workspace change and T005 break nothing locally (quickstart A6): `docker compose build`; `docker buildx build --platform linux/arm64 -f backend/services/identity/Dockerfile backend` succeeds; then `docker compose up -d --wait` and `docker compose run --rm smoke all` pass. If the gateway, dispatcher or smoke images fail `npm ci` after the lockfile change, add `infra/aws/package.json` to the manifests copied in `infra/local/gateway/Dockerfile`, `infra/local/event-dispatcher/Dockerfile` and `infra/local/smoke/Dockerfile`
- [X] T007 [P] Make the frontend build reproducible (FR-005, research R2 step 4): in `frontend/web/vite.config.ts`, pass `version: { name: process.env.TEAMPULSE_VERSION }` to `sveltekit({...})` only when the variable is set, so local builds keep SvelteKit's default; check that two builds with the same `TEAMPULSE_VERSION` produce identical `frontend/web/build/` trees (`diff -r`), and that `npm test -w @teampulse/web` still passes
- [X] T008 [P] Add a "CDK conventions" section to `CLAUDE.md`, next to the C# conventions, from R18: the folder rules (`services/<service>/` one file per AWS piece, `platform/<area>/` one AWS service per file, `building-blocks/`, `stacks/` compose only, Lambdas in their owning service's folder), the dependency interfaces (`dependencies.ts`, `ServiceRuntime`, `PublicApiRoute`, CDK interfaces only), and the comment rule (one- or two-line header and TSDoc comments with requirement or decision IDs; inline comments only on non-obvious AWS settings; never restating the code)

**Checkpoint**: an empty CDK app synthesizes, the services build for ARM64, the frontend builds
reproducibly, Compose still passes, and the conventions are in CLAUDE.md.

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: configuration, test helpers, the comment check, the network, and the building blocks
every service is made from.

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [X] T009 [P] Test settings in `aws/test/settings.test.ts`: `egress` defaults to `public` and rejects any other value but `nat-gateway` with the message of `data-model.md` §1 `egress`; `imageTag` missing fails only when `Services` is synthesized; `schedule:<name>` must name a `schedules.json` entry and match the daily pattern; `frontendBuildPath` resolves from the repository root and must contain `200.html`; `lambdaRuntime` defaults to `nodejs26.x` and rejects anything but `nodejs24.x` with the message of `data-model.md` §1 `lambdaRuntime` (`data-model.md` §1)
- [X] T010 [P] Test the shared-file readers in `aws/test/shared-files.test.ts`: `routing.json` yields 16 rules with unique names and known targets, rejecting a duplicate name or an unknown target as the dispatcher does; `schedules.json` yields `reminder-due-daily`; `tables.json` yields the 5 tables of `data-model.md` §9 (tables); the queue values equal `infra/local/elasticmq/elasticmq.conf` (`data-model.md` §9 queues)
- [X] T011 [P] Write the comment check `aws/test/doc-comments.test.ts` (FR-052, R18): with the TypeScript compiler API, for every `.ts` and `.js` file under `aws/bin`, `aws/src` and `aws/scripts`, fail when the file doesn't start with a comment, when that header comment cites no requirement or decision ID (`FR-\d{3}`, `SC-\d{3}`, `D\d+` or `R\d+`), or when an exported class, interface, type, function, constant or exported class member has no `/** … */` comment; print the file and declaration for each miss
- [X] T012 [P] Test the network's assignment variant in `aws/test/platform/network.test.ts`: subnet ranges, route tables and default routes per `data-model.md` §4.1 (assignment column), no NAT Gateway, `MapPublicIpOnLaunch` false on the app subnets, S3 and DynamoDB gateway endpoints routed from the app route tables only, and the three security groups exactly as `data-model.md` §4.2, with `alb-sg`'s inbound peer being the prefix-list lookup's output (R4)

### Implementation for the foundation

- [X] T013 [P] Implement `aws/src/config/settings.ts`: read and validate the context values of `data-model.md` §1, with the messages T009 expects
- [X] T014 [P] Implement `aws/src/config/shared-files.ts`: read `contracts/events/routing.json`, `contracts/events/schedules.json` and `infra/local/dynamodb/tables.json` relative to the repository root, with the dispatcher's checks, and export the queue values of `data-model.md` §9 with a comment pointing at `elasticmq.conf`
- [X] T015 [P] Implement `aws/src/config/names.ts`: the fixed names of `data-model.md` §3 and the tag `project=teampulse`
- [X] T016 [P] Implement the test helpers `aws/test/helpers.ts`: synthesize the whole app in-process with given context (default `imageTag=test`, `frontendBuildPath` = `aws/test/fixtures/frontend-build`) and return each stack's `Template`; and `standInStack()`, an empty stack with a test VPC, cluster, ALB listener and imported stand-in resources (`Table.fromTableName`, `EventBus.fromEventBusName`, `Secret.fromSecretNameV2`, `Queue.fromQueueArn`, `Repository.fromRepositoryName`) for building one service alone (FR-053). Create `aws/test/fixtures/frontend-build/200.html`
- [X] T017 [P] Implement `aws/src/platform/network/cloudfront-prefix-list.ts`: an `AwsCustomResource` calling `ec2:DescribeManagedPrefixLists` for `com.amazonaws.global.cloudfront.origin-facing`, exposing the ID (`data-model.md` §11 `CloudFrontPrefixList`)
- [X] T018 [P] Implement `aws/src/platform/network/vpc.ts` for the assignment variant (R4): `10.0.0.0/16`, two AZs, subnet groups `public`, `app`, `data` in that order per `data-model.md` §4.1, `natGateways: 0`, app subnets without `mapPublicIpOnLaunch`
- [X] T019 [P] Implement `aws/src/platform/network/gateway-endpoints.ts` (S3 and DynamoDB on the app subnets only) and `aws/src/platform/network/security-groups.ts` (`alb-sg`, `svc-sg`, `db-sg` per `data-model.md` §4.2, taking the prefix-list ID as a parameter)
- [X] T020 Implement `aws/src/stacks/network-stack.ts` composing T017–T019 and exposing the VPC, the subnet selections and the three groups; wire it in `aws/bin/teampulse.ts` with the settings and `Tags.of(app).add('project', 'teampulse')`, leaving a marked place for the other six stacks in D30 order
- [X] T021 [P] Implement `aws/src/building-blocks/teampulse-service.ts` (the `TeamPulseService` interface: ECS service, log group, optional target group, R18) and `aws/src/services/service-runtime.ts` (`ServiceRuntime` and `PublicApiRoute` of `data-model.md` §13 shared parts)
- [X] T022 [P] Implement `aws/src/building-blocks/fargate-service.ts`: given a name, a `ServiceRuntime`, container settings (environment, secrets, Service Connect options) and roles, create the log group `/teampulse/services/<name>` (7 days), the ARM64 0.25 vCPU / 0.5 GB task definition, the container on 8080 with the `127.0.0.1:8080/health` check and `awslogs`, and the Fargate service per R6 (desired 1, circuit breaker with rollback, grace period 120 s, app subnets, `svc-sg`, `assignPublicIp` from the runtime)
- [X] T023 [P] Implement `aws/src/building-blocks/load-balancer-route.ts` (IP target group on 8080, `/health` every 15 s, healthy after 2, deregistration 10 s; a listener rule with the given priority, path patterns and the `X-Origin-Verify` condition as a dynamic reference, R5) and `aws/src/building-blocks/service-scaling.ts` (1 to 2 tasks, CPU at 70%, optionally `ALBRequestCountPerTarget` at 600 a minute, R6)

**Checkpoint**: `npm test -w @teampulse/aws` passes T009–T012, including the comment check; the
network synthesizes.

---

## Phase 3: User Story 1 - Deploy the whole system and use it over HTTPS (Priority: P1) 🎯 MVP

**Goal**: one command deploys repositories, images, data, the six services with the bus and queues
they need, and the frontend, and the walkthrough works at the public HTTPS address.

**Independent Test**: from an empty account, `npm run deploy` then the walkthrough in a browser at
`AppUrl` (quickstart B2–B5), and the `cloud` check's steps 1–4.

### Tests for User Story 1

- [X] T024 [P] [US1] Test the data platform in `aws/test/platform/data.test.ts`: RDS PostgreSQL 18.6, `db.t4g.micro`, 20 GB gp3, encrypted, single-AZ, not public, in the data subnets with `db-sg`, parameter group `rds.force_ssl=1`, backup 1 day, no final snapshot; the five tables equal to `tables.json` (`data-model.md` §9 tables); the secrets of `data-model.md` §5 exist with generated values; outputs `AdminPasswordSecretArn` and `DatabaseEndpoint` (`data-model.md` §2)
- [X] T025 [P] [US1] Test the edge in `aws/test/platform/edge.test.ts`: the bucket blocks public access, enforces SSL and is reached only through OAC; the default behavior uses `CachingOptimized`, redirects to HTTPS and runs the SPA function on viewer request; the `/api/*` behavior uses the ALB origin over HTTP with `CachingDisabled`, `AllViewerExceptHostHeader`, all methods and the `X-Origin-Verify` header as a dynamic reference; `BucketDeployment` invalidates `/*`; the ALB listener's default action is a fixed 403; output `AppUrl` (R5)
- [X] T026 [P] [US1] Test the CloudFront Function in `aws/test/platform/spa-rewrite.test.ts` by evaluating its source: `/` and `/habits/team` become `/200.html`; `/_app/immutable/a.js` and `/favicon.png` are unchanged (R5)
- [X] T027 [P] [US1] Test the bootstrap script in `aws/test/db-bootstrap.test.ts` with `testcontainers` and `postgres:18.6-alpine3.24`: a master role with `CREATEROLE` and `CREATEDB` but not superuser (as RDS); run `aws/db-bootstrap/bootstrap.sh` twice with the same passwords, then once with a changed password; assert the four databases and `<service>_svc` roles exist, each role connects only to its own database, the changed password works, and no password appears in the output (R7)
- [X] T028 [P] [US1] Test Identity alone in `aws/test/services/identity.test.ts` with `standInStack()`: environment per `data-model.md` §6.1 (Identity column), secrets per §6.2 and §5 (Identity rows), task role with no policy and execution role per §8 (Identity rows), route `/api/identity/*` with the origin condition at the priority of `data-model.md` §6 (Rule priority column), scaling on CPU and requests, no Service Connect; the service's constructor accepts only `IdentityDependencies` (`data-model.md` §13 Identity row)
- [X] T029 [P] [US1] Test Habit alone in `aws/test/services/habit.test.ts`: `data-model.md` §6.1 (Habit column), §6.2, §8 (Habit rows), routes `/api/habits` and `/api/habits/*`, Service Connect server `habit:8080`, dependencies per §13 (Habit row)
- [X] T030 [P] [US1] Test Event Tracking alone in `aws/test/services/tracking.test.ts`: `data-model.md` §6.1 (Tracking column, including `HabitApi__BaseUrl`), §6.2, §8 (Tracking rows), route `/api/tracking/*`, Service Connect client, dependencies per §13 (Event Tracking row)
- [X] T031 [P] [US1] Test Challenge alone in `aws/test/services/challenge.test.ts`: `data-model.md` §6.1 (Challenge column), §6.2, §8 (Challenge rows), routes `/api/challenges` and `/api/challenges/*`, dependencies per §13 (Challenge row)
- [X] T032 [P] [US1] Test Insight alone in `aws/test/services/insight.test.ts`: `data-model.md` §6.1 (Insight column), no secrets (§6.2), §8 (Insight rows), route `/api/insights/*`, dependencies per §13 (Insight row)
- [X] T033 [P] [US1] Test Notification alone in `aws/test/services/notification.test.ts`: `data-model.md` §6.1 (Notification column), no secrets, §8 (Notification rows), no target group or listener rule, scaling on CPU only, the log group `/teampulse/notifications` (7 days), dependencies per §13 (Notification row)

### Implementation for User Story 1

- [X] T034 [P] [US1] Implement `aws/src/platform/registry/repositories.ts` (the six repositories of `data-model.md` §3: scan on push, immutable tags, keep the last 3 images, `emptyOnDelete`, `RemovalPolicy.DESTROY`) and `aws/src/stacks/registry-stack.ts` with the `RepositoryUri<Service>` outputs (`data-model.md` §2)
- [X] T035 [P] [US1] Implement `aws/src/platform/data/secrets.ts`: the four database secrets, the initial administrator secret and the origin header secret per `data-model.md` §5 (32 alphanumeric characters, generated names), each exposed on its own so a service can be given only its own
- [X] T036 [P] [US1] Implement the signing key pair: the handler `aws/src/handlers/signing-key-pair.ts` (Create generates RSA 2048 with `node:crypto` and stores the PKCS#8 private key; Update derives the public key from the stored key; Delete does nothing; never logs a key) and `aws/src/platform/data/signing-key-pair.ts` (the secret with a placeholder value, a `Provider` whose role reads and writes only that secret, exposing the public key) per `data-model.md` §11 `SigningKeyPair` and §8 `SigningKeyPair handler` row (R8)
- [X] T037 [P] [US1] Implement `aws/src/platform/data/database.ts` (RDS per R7 and `data-model.md` §5 RDS master row: engine 18.6, `db.t4g.micro`, gp3 20 GB, encrypted, single-AZ, data subnets, `db-sg`, parameter group with `rds.force_ssl=1`, backups 1 day and deleted with the instance, `RemovalPolicy.DESTROY`, `autoMinorVersionUpgrade` off) and `aws/src/platform/data/dynamodb-tables.ts` (one table per `tables.json` entry, `data-model.md` §9 tables, each exposed by name)
- [X] T038 [US1] Implement `aws/src/stacks/data-stack.ts` composing T035–T037, with the outputs of `data-model.md` §2 (`TeamPulse-Data`)
- [X] T039 [P] [US1] Implement `aws/src/platform/events/event-bus.ts` (bus `teampulse`) and `aws/src/platform/events/queues.ts` (the queues of `data-model.md` §9: SSE-SQS, the notification queue's visibility, wait, retention and redrive; `notification-dlq`'s retention), then `aws/src/stacks/eventing-stack.ts` composing them with output `NotificationQueueUrl`. Routing rules, Lambdas and schedules come in US2
- [X] T040 [P] [US1] Write `aws/db-bootstrap/bootstrap.sh` per R7: POSIX `sh`, `set -eu`, `PGSSLMODE=require`; for identity, habit, tracking and challenge: create the role or reset its password, grant the role to the master user, create the database if missing via `\gexec`, revoke `CONNECT` from `PUBLIC` and grant it to the role; passwords from `IDENTITY_DB_PASSWORD` and the like (`data-model.md` §5), passed as `psql` variables and never echoed
- [X] T041 [US1] Implement the bootstrap runner: handlers `aws/src/handlers/database-bootstrap.ts` (`onEvent`: `ecs:RunTask` with the task definition, subnets, `svc-sg` and public-address flag from the properties; `isComplete`: `ecs:DescribeTasks` until `STOPPED`, success on exit code 0, failure with the stop reason) and `aws/src/platform/data/database-bootstrap.ts` (the Fargate task definition with `public.ecr.aws/docker/library/postgres:18.6-alpine3.24`, the script as command, the secrets of `data-model.md` §5 for `db-bootstrap`, a log group; a `Provider` with 15-minute timeout and 15 s interval; a custom resource whose properties include the script's hash and the secret ARNs), per `data-model.md` §11 `DatabaseBootstrap` and §8 bootstrap rows
- [X] T042 [P] [US1] Implement `aws/src/platform/compute/cluster.ts` (cluster `teampulse`, Container Insights off, Service Connect namespace `teampulse.local`) and `aws/src/platform/edge/load-balancer.ts` (internet-facing ALB in the public subnets with `alb-sg`, HTTP listener 80, default fixed 403, output `LoadBalancerDnsName`)
- [X] T043 [P] [US1] Create the Identity folder `aws/src/services/identity/`: `dependencies.ts` (`IdentityDependencies`, `data-model.md` §13 Identity row), `container.ts` (environment §6.1 Identity column, secrets §6.2), `permissions.ts` (execution role and empty task role, §8 Identity rows, explicit statements), `routing.ts` (`/api/identity/*` on `LoadBalancerRoute`), `scaling.ts` (CPU and requests), `identity-service.ts` (composes them on `FargateService`, implements `TeamPulseService`)
- [X] T044 [P] [US1] Create the Habit folder `aws/src/services/habit/` with the same six files: `data-model.md` §13 Habit row, §6.1 Habit column, §6.2, §8 Habit rows (`events:PutEvents` on the bus), routes `/api/habits` and `/api/habits/*`, and the Service Connect server `habit:8080` in `container.ts`
- [X] T045 [P] [US1] Create the Event Tracking folder `aws/src/services/tracking/` with the same six files: `data-model.md` §13 Event Tracking row, §6.1 Tracking column, §6.2, §8 Tracking rows (bus, `tracking-streaks` read), route `/api/tracking/*`, and the Service Connect client in `container.ts`
- [X] T046 [P] [US1] Create the Challenge folder `aws/src/services/challenge/` with the same six files: `data-model.md` §13 Challenge row, §6.1 Challenge column, §6.2, §8 Challenge rows (bus, `challenge-progress` read), routes `/api/challenges` and `/api/challenges/*`
- [X] T047 [P] [US1] Create the Insight folder `aws/src/services/insight/` with the same six files: `data-model.md` §13 Insight row, §6.1 Insight column, §8 Insight rows (both `insight-*` tables read), route `/api/insights/*`
- [X] T048 [P] [US1] Create the Notification folder `aws/src/services/notification/`: `dependencies.ts` (§13 Notification row), `container.ts` (§6.1 Notification column), `permissions.ts` (§8 Notification rows), `scaling.ts` (CPU only), `notification-log.ts` (the log group `/teampulse/notifications`, 7 days, D27; no role but the worker's task role may write to it), `notification-service.ts` (no route)
- [X] T049 [US1] Implement `aws/src/stacks/services-stack.ts`: create the cluster and ALB (T042) and the `DatabaseBootstrap` (T041), then instantiate the six service classes (T043–T048), each given only its dependency interface filled from the other stacks and each depending on the bootstrap; output `ClusterName`. Each service's `routing.ts` takes its rule priority from `data-model.md` §6 (Rule priority column); the stack sets none
- [X] T050 [P] [US1] Implement `aws/src/platform/edge/spa-rewrite.js` (`cloudfront-js-2.0`: rewrite a URI whose last segment has no `.` to `/200.html`) and `aws/src/platform/edge/static-site-bucket.ts` (private, public access blocked, SSL enforced, S3-managed encryption, `autoDeleteObjects`, `RemovalPolicy.DESTROY`)
- [X] T051 [US1] Implement `aws/src/platform/edge/cloudfront.ts` per R5 (price class 100, HTTP/2 and 3, default root `200.html`; default behavior with OAC, the function and the security-headers policy; `/api/*` on the ALB with the origin header secret as a dynamic reference; `BucketDeployment` from `frontendBuildPath` with `prune`, 512 MB and `distributionPaths: ['/*']`) and `aws/src/stacks/frontend-stack.ts` composing T050 and it, with outputs `AppUrl`, `DistributionId`, `BucketName`
- [X] T052 [US1] Add the Registry, Data, Eventing, Services and Frontend stacks to `aws/bin/teampulse.ts` with the dependencies of `data-model.md` §2
- [X] T053 [P] [US1] Implement `aws/scripts/aws.ts`: the prerequisite checks of contracts/deployer-interface.md (caller identity and region, `docker buildx`, the `CDKToolkit` stack) with exit code 2 and one line per missing piece, and a reader for the stack outputs of `data-model.md` §2
- [X] T054 [P] [US1] Implement `aws/scripts/images.ts`: the tag (12-character commit; with `--allow-dirty`, plus a UTC timestamp; refuse a dirty tree otherwise), ECR login, and for each service `docker buildx build --platform linux/arm64 --provenance=false -f backend/services/<service>/Dockerfile backend --push` unless `ecr:DescribeImages` already finds the tag (R2, R3)
- [X] T055 [US1] Implement `aws/scripts/deploy.ts` (R2 steps 1–5): checks, `cdk deploy TeamPulse-Registry`, images, `TEAMPULSE_VERSION=<tag> npm run build -w @teampulse/ui-components -w @teampulse/web` (R2 step 4, FR-005), `cdk deploy --all -c imageTag=<tag> --require-approval never` passing through extra `-c` values, then print `AppUrl`, `DashboardUrl` when present, and the command that reads the administrator password; exit codes per contracts/deployer-interface.md
- [X] T056 [P] [US1] Make the smoke harness read the administrator password from `INITIAL_ADMIN_PASSWORD` when set, and from the secret file otherwise, in `smoke/identity-client.ts`
- [X] T057 [US1] Add the named-only `cloud` check with steps 1–4 of contracts/cloud-verification.md (app over HTTPS and a deep link; administrator sign-in and an authenticated `GET /api/identity/me`; the two teams, members and manager; the walkthrough, with the p95 of every request in steps 1, 2 and 4 under 2 s, SC-004) in `smoke/checks/cloud.ts`, registered in `smoke/registry.ts`, reading only the environment that contract lists
- [X] T058 [US1] Implement `aws/scripts/verify.ts`: read the outputs `AppUrl`, `AdminPasswordSecretArn`, `LoadBalancerDnsName`, `ClusterName`, `DatabaseEndpoint`, `NotificationQueueUrl`; read the password from Secrets Manager; list the tasks' public addresses (ECS `ListTasks`/`DescribeTasks`, EC2 `DescribeNetworkInterfaces`); run `node infra/local/smoke/src/main.ts cloud` with the environment of contracts/cloud-verification.md, passing `CLOUD_PIPELINE_MEMBERS` through when set; return its exit code; never print the password
- [ ] T059 [US1] Part B: in a clean account, time `npm run deploy -w @teampulse/aws`; then quickstart B3–B5 and B7 (including the gitleaks scan of one pushed image, SC-006), and `npm run verify -w @teampulse/aws` (steps 1–4 pass). If step 2's authenticated `GET` fails, switch `aws/src/platform/edge/cloudfront.ts` to R5's fallback cache policy, cover it in `aws/test/platform/edge.test.ts`, and record the outcome in research.md R5. Create `specs/008-aws-deployment/validation.md` and record the results
- [ ] T060 [US1] Part B: quickstart B8, two Identity tasks started together against the fresh database; record the outcome in research.md R6 and `specs/008-aws-deployment/validation.md`

**Checkpoint**: the walkthrough works at the public address; the request path is fully deployed (MVP).

---

## Phase 4: User Story 2 - The event pipeline works in the cloud (Priority: P1)

**Goal**: the three Lambdas in their services' folders, the rules from `routing.json`, the schedule,
and the notification queue's consumers, so a logged day produces streaks, progress, analytics and
notifications.

**Independent Test**: quickstart B6 (the `cloud` check's steps 5–7) and B9.

### Tests for User Story 2

- [X] T061 [P] [US2] Test the three Lambdas alone in `aws/test/services/consumers.test.ts` with `standInStack()`: each of `data-model.md` §7's functions is `nodejs26.x`, ARM64, 256 MB, 30 s, outside the VPC, async invoke 2 retries and 21600 s maximum age, dead-letter queue `<function>-dlq`, environment per §7, log group `/aws/lambda/<function>` (7 days), role per §8 `<function>` rows, constructor accepting only its dependencies (§13 Lambda rows)
- [X] T062 [P] [US2] Test the event platform in `aws/test/platform/events.test.ts`: one scheduled rule on the default bus per `schedules.json` entry with the entry's expression or the `schedule:<name>` override and an SQS target whose input template has slice 8's R10 shape; the notification queue policy admits the eight `*-to-notification` rules and the scheduled rule by source ARN (`data-model.md` §9 queues)
- [X] T063 [P] [US2] Test routing parity over the whole app in `aws/test/app/routing-parity.test.ts`: exactly one rule on bus `teampulse` per `routing.json` entry, named as the entry, with pattern `{source:[…], detail-type:[…]}` and the entry's targets (the named Lambda or the `notification` queue), and no other rule on that bus (FR-026)
- [X] T064 [P] [US2] Test the reminder message in `aws/test/reminder-message.test.ts`: the body that `aws/scripts/reminders.ts` builds for a given id, date, account and region equals the scheduled rule's input template from the synthesized Eventing stack rendered with the same values (contracts/cloud-verification.md, "The reminder message")

### Implementation for User Story 2

- [X] T065 [US2] Implement `aws/src/building-blocks/consumer-function.ts` per R10: `NodejsFunction` from a given handler path, export `handler`, `projectRoot` the repository root, `depsLockFilePath` the root `package-lock.json`, runtime from the `lambdaRuntime` setting (`data-model.md` §1 `lambdaRuntime`; `new Runtime(<value>, RuntimeFamily.NODEJS)` if 2.278.0 lacks the constant, R1), ARM64, 256 MB, 30 s, ESM output, target `node26`, source maps with `NODE_OPTIONS=--enable-source-maps`, the `createRequire` banner, nothing external; its own `<function>-dlq` (14 days), async invoke settings and log group; role statements passed in by the caller
- [X] T066 [P] [US2] Implement `aws/src/services/tracking/streak-processor.ts`: `StreakProcessorDependencies` (§13 `streak-processor` row) and the function on `ConsumerFunction` from `backend/lambdas/streak-processor/src/handler.ts`, environment per `data-model.md` §7 and permissions per §8 `<function>` rows (publishes)
- [X] T067 [P] [US2] Implement `aws/src/services/challenge/challenge-processor.ts` the same way (§13 and §7 `challenge-processor` rows; publishes)
- [X] T068 [P] [US2] Implement `aws/src/services/insight/analytics-aggregator.ts` the same way (§13 and §7 `analytics-aggregator` rows; both insight tables; the bus's name only, for `EVENT_BUS_NAME`, with no `events:PutEvents` grant)
- [X] T069 [P] [US2] Implement `aws/src/platform/events/routing-rules.ts`: one rule per `routing.json` entry from `shared-files.ts`, taking the bus, a function-by-name map and the notification queue, with `LambdaFunction` or `SqsQueue` targets (R10); it imports no service
- [X] T070 [P] [US2] Implement `aws/src/platform/events/schedules.ts`: one rule per `schedules.json` entry on the default bus, the expression from the entry or the `schedule:<name>` context (`data-model.md` §1), and an `SqsQueue` target with slice 8's R10 transformer via `RuleTargetInput.fromObject` and `EventField.fromPath`
- [X] T071 [US2] Extend `aws/src/stacks/eventing-stack.ts`: instantiate the three Lambdas (T066–T068) with their dependencies from the Data stack, then the routing rules (T069) and schedules (T070)
- [X] T072 [US2] Implement `aws/scripts/reminders.ts` (contracts/deployer-interface.md, `reminders`): parse `--date` and `--schedule`, build the message with an exported function used by T064 and the `cloud` check, and send it to `NotificationQueueUrl`
- [X] T073 [P] [US2] Add `@aws-sdk/client-cloudwatch-logs` 3.1169.0 to `infra/local/smoke/package.json` and implement `smoke/cloud-logs.ts`: poll `FilterLogEvents` on `NOTIFICATION_LOG_GROUP` for a user's entries until a deadline, check that a `notificationId` appears in no `/teampulse/services/*` group, and validate entries against `contracts/notifications/notification-entry.schema.json` with `smoke/event-schema.ts`
- [X] T074 [US2] Add steps 5–7 of contracts/cloud-verification.md (pipeline timings per member over `CLOUD_PIPELINE_MEMBERS` members, p95 under 10 s and every member within 30 s, SC-003; notification entries, the reminder run through the T072 message builder) to `smoke/checks/cloud.ts`
- [ ] T075 [US2] Part B: `npm run deploy` (only Eventing changes), `npm run verify -w @teampulse/aws` (steps 1–7 pass), and quickstart B9 (an invalid event reaches each consumer's dead-letter queue); record the results in `specs/008-aws-deployment/validation.md`

**Checkpoint**: the whole event flow runs in AWS; US1 still passes.

---

## Phase 5: User Story 3 - Only the front door is reachable, and privacy holds (Priority: P2)

**Goal**: NACLs, exact least privilege across every role, no secret where it shouldn't be, and
probes proving the front-door-only boundary and the manager refusal in the cloud.

**Independent Test**: quickstart A2 and A5 (IAM, secrets and network tests), then B6 steps 8–10, B13
and B14.

### Tests for User Story 3

- [X] T076 [P] [US3] Extend `aws/test/platform/network.test.ts` with the NACLs of `data-model.md` §4.3: `nacl-app` on both app subnets and `nacl-data` on both data subnets in the assignment variant, every entry with its number, action, protocol, ports and CIDR, and no other entries
- [X] T077 [P] [US3] Test roles over the whole app in `aws/test/app/iam.test.ts`: every execution, task, Lambda and handler role's statements equal `data-model.md` §8 action by action and resource by resource (Identity's task role has no policy); the only `Resource: "*"` statements are R11's exceptions; no role has `logs:GetLogEvents`, `logs:FilterLogEvents` or `logs:StartQuery` on `/teampulse/notifications`
- [X] T078 [P] [US3] Test secrets over every synthesized template in `aws/test/app/secrets.test.ts`: no `SecretString` literal, no `-----BEGIN` block, no value from a `GenerateSecretString` template; every container secret is an ECS secret by ARN; the origin header appears only as `{{resolve:secretsmanager:…}}`; no output holds a secret (`data-model.md` §5)

### Implementation for User Story 3

- [X] T079 [US3] Implement `aws/src/platform/network/network-acls.ts` (`nacl-data` in both variants, `nacl-app` in the assignment variant, entries and rule numbers per `data-model.md` §4.3, with one-line inline comments on the deny rule and the return-traffic rule) and add it to `aws/src/stacks/network-stack.ts`
- [X] T080 [US3] Make every role pass T077: correct any statement in the six `aws/src/services/*/permissions.ts`, the three Lambda files, `aws/src/platform/data/database-bootstrap.ts` and `signing-key-pair.ts` that differs from `data-model.md` §8, and record any exception the CDK forces in research.md R11
- [X] T081 [US3] Add steps 8–10 of contracts/cloud-verification.md (manager refusal; the ALB and task-address probes with a 5 s timeout; the database endpoint resolving only into `10.0.4.0/23`) to `smoke/checks/cloud.ts`
- [ ] T082 [US3] Part B: `npm run deploy`, `npm run verify -w @teampulse/aws` (steps 1–10 pass), then quickstart B13 and B14 in the console; record the results in `specs/008-aws-deployment/validation.md`

**Checkpoint**: the security boundary is tested in CI and proven in the deployment.

---

## Phase 6: User Story 4 - Operators see health, failures and alarms in one place (Priority: P3)

**Goal**: metric filters, the task-stop rule, ten alarms, one dashboard and the saved correlation
query, each in its own monitoring file.

**Independent Test**: quickstart B10–B12.

### Tests for User Story 4

- [X] T083 [P] [US4] Test monitoring in `aws/test/platform/monitoring.test.ts`: exactly ten alarms, each with the metric, statistic, period, threshold, evaluation and `notBreaching` missing data of `data-model.md` §10; the `AuthFailures` filter on each of the five public services' log groups with `{ $.eventName = "auth_failed" }`; the task-stop rule on the default bus matching `STOPPED` with stop code `EssentialContainerExited` or `TaskFailedToStart` for cluster `teampulse`, targeting `/teampulse/ecs/task-stops`, with its `ServiceRestarts` filter; a dashboard widget per alarm; the saved query over the service, Lambda and notification log groups; 7-day retention on every log group (R12)

### Implementation for User Story 4

- [X] T084 [P] [US4] Implement `aws/src/platform/monitoring/metric-filters.ts` (`AuthFailures` on each given `TeamPulseService` log group of a public service) and `aws/src/platform/monitoring/task-stop-events.ts` (the rule, the log group `/teampulse/ecs/task-stops` with the resource policy EventBridge needs, the `ServiceRestarts` filter)
- [X] T085 [P] [US4] Implement `aws/src/platform/monitoring/alarms.ts`: the ten alarms of `data-model.md` §10, named per §3, taking the ALB, the queues and the metrics as parameters
- [X] T086 [P] [US4] Implement `aws/src/platform/monitoring/dashboard.ts` (dashboard `TeamPulse`: one row per alarm kind, ECS CPU and memory per `TeamPulseService`, Lambda invocations and durations) and `aws/src/platform/monitoring/correlation-query.ts` (the Logs Insights query "Follow a correlation ID")
- [X] T087 [US4] Implement `aws/src/stacks/monitoring-stack.ts` composing T084–T086 from the six `TeamPulseService`s, the queues and the Lambdas, with output `DashboardUrl`, and add it to `aws/bin/teampulse.ts` after Services and Eventing
- [ ] T088 [US4] Part B: deploy, then provoke each alarm (quickstart B10), follow one correlation ID with the saved query (B11) and check the log groups (B12); record each provoking command for the guide (T097) and the timings in `specs/008-aws-deployment/validation.md`

**Checkpoint**: every alarm has been seen to fire and clear.

---

## Phase 7: User Story 5 - Tear it down and bring it back (Priority: P3)

**Goal**: teardown that leaves nothing billable, proven by a leftovers report, and redeploys that keep
secrets and data and roll back a failing service.

**Independent Test**: quickstart B15, B17 and B18.

### Tests for User Story 5

- [X] T089 [P] [US5] Test hygiene over the whole app in `aws/test/app/hygiene.test.ts`: every taggable resource carries `project=teampulse`; no resource has a `Retain` or `Snapshot` deletion or update-replace policy; the repositories empty on delete; the bucket auto-deletes objects; every declared log group is deleted with its stack (`data-model.md` §12)

### Implementation for User Story 5

- [X] T090 [P] [US5] Implement `aws/scripts/leftovers.ts` per R13 and contracts/deployer-interface.md: the Resource Groups Tagging API for `project=teampulse`, plus load balancers, NAT gateways, public IPv4 addresses, RDS instances and snapshots, `teampulse/*` repositories, `teampulse-*` buckets and `/teampulse/*` and `/aws/lambda/TeamPulse-*` log groups in the region; `CDKToolkit` on its own line; exit 1 if anything else is listed
- [X] T091 [US5] Implement `aws/scripts/destroy.ts`: `cdk destroy --all --force`, delete the remaining `/aws/lambda/TeamPulse-*` log groups, then run `leftovers` and return its exit code
- [X] T092 [US5] Fix whatever T089 finds, in the platform or service file that owns the resource (removal policies, tags the `Tags` aspect misses)
- [ ] T093 [US5] Part B: quickstart B15 (first an unchanged redeploy, where `npx cdk diff` shows no differences, FR-005; then a one-service change redeploys only that service; a crashing image rolls back by itself), B17 (`npm run destroy` exits 0) and B18 (a second deploy, verify and destroy cycle from the same commit; the administrator password differs); record the results in `specs/008-aws-deployment/validation.md`

**Checkpoint**: two full cycles done; the account holds nothing but `CDKToolkit`.

---

## Phase 8: User Story 7 - An evaluator understands the cloud deployment (Priority: P3)

**Goal**: the deployment guide, the screenshot checklist and screenshots, the README section and a
network diagram that matches what is deployed.

**Independent Test**: a reader with no AWS access answers Story 7's questions from the documents.

- [X] T094 [P] [US7] Write `docs/deployment/aws.md` per R16: prerequisites; one-time preparation (`npx cdk bootstrap` from `infra/aws`, the account limits and CloudFront account verification of R16); deploy; the administrator password command (contracts/deployer-interface.md, `AdminPasswordSecretArn`); verify; a reminder run; "Provoking each alarm" (from T088); operators' read access to `/teampulse/notifications` (the account's own IAM principals, no product role, slice 8 FR-023); teardown and leftovers; the cost table of system design 9.3; the production variant (`-c egress=nat-gateway`, not deployed); the CloudFront-to-ALB HTTP hop and its production answer (a domain with an ACM certificate, plan Complexity Tracking); one deployment per account and region (spec edge case); the `-c lambdaRuntime=nodejs24.x` fallback; "Where each service's AWS setup lives" (`infra/aws/src/services/<service>/`, R18); troubleshooting (a missing image tag, a failed bootstrap and where its log is, two Identity tasks for B8)
- [X] T095 [P] [US7] Write `docs/deployment/screenshots/README.md`: one line per screenshot of Story 7 scenario 3, naming the console page and what it must show (VPC and subnets, route tables, security groups, NACLs, gateway endpoints, ALB rules and target health, CloudFront behaviors and origins, ECS services and scaling, ECR repositories and scan results, RDS settings, DynamoDB tables, the bus and rules, the Lambdas' configuration, the queues, Secrets Manager names only, IAM roles, log groups, the dashboard, the alarms, the running app)
- [X] T096 [P] [US7] Add a "Cloud deployment" section to `README.md`: the stand-in mapping of system design 9.1, links to the diagram, the guide and the screenshots, cost, and the deploy-then-destroy policy (FR-047)
- [X] T097 [P] [US7] Update `docs/architecture/aws-architecture.drawio`: `rt-public-a` and `rt-public-b`, the stack boundaries of D30, the NACL and security group labels of `data-model.md` §4; check every subnet, route, gateway, endpoint and group it draws against a deployment (Story 7 scenario 4)
- [ ] T098 [US7] Part B: capture the checklist's screenshots into `docs/deployment/screenshots/`, with account IDs, ARNs containing account IDs, and the CloudFront domain blurred (FR-046)

**Checkpoint**: the documentation deliverables are complete.

---

## Phase 9: User Story 6 - The production network variant from the same definition (Priority: P4)

**Goal**: `-c egress=nat-gateway` produces the private app tier with one NAT Gateway; nothing else
differs.

**Independent Test**: quickstart A3 and A4.

### Tests for User Story 6

- [X] T099 [P] [US6] Test both variants in `aws/test/app/variants.test.ts`: with `egress=nat-gateway`, one NAT Gateway in the first public subnet, the app route tables' default route through it, no `nacl-app`, `assignPublicIp` false on all six services and the bootstrap task; a diff of both variants' templates shows only the differences of system design 9.2's comparison table (Story 6 #2)

### Implementation for User Story 6

- [X] T100 [US6] Add the production variant to `aws/src/platform/network/vpc.ts` (app subnets `PRIVATE_WITH_EGRESS`, `natGateways: 1` in the public group) and `aws/src/platform/network/network-acls.ts` (no `nacl-app`), and set the public-address flag of `ServiceRuntime` from the variant in `aws/src/stacks/services-stack.ts` (R4, `data-model.md` §4.1 production column)

**Checkpoint**: both variants synthesize and are tested; only the assignment variant is deployed.

---

## Phase 10: Polish & cross-cutting concerns

**Purpose**: CI, the repository's guidance, and the end-to-end validation.

- [X] T101 Add to the Node job of `.github/workflows/ci.yml`, after `npm test`: `npm run synth -w @teampulse/aws` and `npm run synth -w @teampulse/aws -- -c egress=nat-gateway`, with no AWS credentials (FR-044, R14)
- [X] T102 [P] Update `CLAUDE.md`: slice 9's status paragraph, the commands (`npm run synth|deploy|destroy|leftovers|verify|reminders -w @teampulse/aws`, the `cloud` smoke check, the Dockerfiles' `$BUILDPLATFORM`), `@teampulse/aws` in the workspace list, and an "AWS deployment slice additions" entry with R1's versions (FR-049); keep T008's CDK conventions in step with the code
- [X] T103 [P] Update `specs/008-aws-deployment/research.md` with anything implementation changed (R1 import style, R5 `Authorization` outcome, R6 concurrent start, R11 exceptions, R18 file names)
- [X] T104 Review every file under `aws/src`, `aws/bin` and `aws/scripts` against FR-050 to FR-053: no file defines another service's resources, no service file imports a stack or another service, every service and Lambda receives only its `data-model.md` §13 dependencies, and comments are one or two lines and don't restate the code; fix what doesn't comply
- [X] T105 Run quickstart Part A in full (A1–A6), fix any failure, and record the result in `specs/008-aws-deployment/validation.md`
- [ ] T106 Run quickstart Part B in full, B1–B19, on one day: deploy, verify, the alarms, screenshots and the demo recording, destroy, the second cycle, and the cost check (SC-001 to SC-010); destroy at the end, confirm `leftovers` exits 0, and record every row's result and the measured SC values in `specs/008-aws-deployment/validation.md`

---

## Dependencies & execution order

### Phase dependencies

- **Setup (Phase 1)**: none. T004 decides how every later Node file is written, so finish it first.
- **Foundational (Phase 2)**: after Setup. Blocks every story. T011 (the comment check) lands before
  any source file it checks grows.
- **US1 (Phase 3)**: after Foundational. The MVP.
- **US2 (Phase 4)**: after US1's Eventing stack (T039) and Data stack (T038); the Lambdas and rules
  join the bus, queues and tables created there.
- **US3 (Phase 5)**: after US1 (the roles exist); its tests can be written alongside US1.
- **US4 (Phase 6)**: after US1 and US2 (it alarms on their resources).
- **US5 (Phase 7)**: after US1; its test anytime after Foundational.
- **US7 (Phase 8)**: T094–T097 can start once US1 is implemented; T098 needs a full deployment
  (after US4).
- **US6 (Phase 9)**: after Foundational and T049; independent of the others.
- **Polish (Phase 10)**: after all stories.

### User story dependencies

- **US1** depends on no other story.
- **US2, US3, US4 and US5** extend what US1 creates.
- **US6** changes only the network files and the runtime flag.
- **US7** documents the others.

### Within each story

- Tests before implementation; confirm they fail first.
- Building blocks before the service folders that use them; platform files and service folders
  before the stacks that compose them; stacks before `bin/teampulse.ts` wiring.
- Part B tasks last, and only when the deployer chooses to spend the money.

### Parallel opportunities

- **Setup:** T002, T003, T005, T007 and T008.
- **Foundational:** tests T009–T012; then T013–T019 and T021–T023.
- **US1:**
  - the ten test files T024–T033;
  - the platform pieces T034–T037, T039, T040, T042 and T050;
  - **the six service folders T043–T048, one per service**;
  - T053, T054 and T056.
- **US2:** tests T061–T064; then the three Lambda files T066–T068 with T069 and T070; T073.
- **US3:** T076–T078.
- **US4:** T084–T086.
- **US7:** T094–T097.
- **US6** can run alongside US2–US5 once T049 exists.

---

## Parallel example: User Story 1

```bash
# The per-service tests, together (each builds one service alone):
Task: "Test Identity alone in aws/test/services/identity.test.ts"
Task: "Test Habit alone in aws/test/services/habit.test.ts"
Task: "Test Event Tracking alone in aws/test/services/tracking.test.ts"
Task: "Test Challenge alone in aws/test/services/challenge.test.ts"
Task: "Test Insight alone in aws/test/services/insight.test.ts"
Task: "Test Notification alone in aws/test/services/notification.test.ts"

# The six service folders, together (each touches only its own folder):
Task: "Create the Identity folder aws/src/services/identity/"
Task: "Create the Habit folder aws/src/services/habit/"
Task: "Create the Event Tracking folder aws/src/services/tracking/"
Task: "Create the Challenge folder aws/src/services/challenge/"
Task: "Create the Insight folder aws/src/services/insight/"
Task: "Create the Notification folder aws/src/services/notification/"
```

---

## Implementation strategy

### MVP first (User Story 1 only)

1. Phase 1 (prove the type-stripped CDK app, T004; write the conventions, T008) and Phase 2.
2. Phase 3: deploy, walk through, `verify` steps 1–4.
3. **Stop and validate**: the request path works at the public address. Destroy if pausing.

### Incremental delivery

1. US1: the app runs in AWS.
2. US2: the event pipeline, with streaks, analytics and notifications.
3. US3: the security boundary tested and proven.
4. US4: alarms and the dashboard.
5. US5: teardown and redeploy proven twice.
6. US7: the guide, screenshots and README; then the demo recording.
7. US6: the production variant, tested without deploying.

Deploy only when a story's Part B task needs it, and destroy at the end of each working session: the
deployment costs about $3.5 a day while it exists (R17).

---

## Notes

- [P] tasks touch different files and don't depend on unfinished tasks.
- The story label maps each task to spec.md for traceability.
- A service's tasks touch only its own folder; shared changes go to `platform/` or `building-blocks/`
  (FR-050, FR-051).
- No service, Lambda or worker code changes in this slice beyond configuration, the Dockerfiles'
  build stage and the app's version name (T007). If a task seems to need one, stop and record it in research.md first (Principle V).
- Never paste a secret, an account ID or a deployment URL into the repository, a commit message or a
  log line.
