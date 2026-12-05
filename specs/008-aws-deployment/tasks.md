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

**Tests**: included, because the spec requires them (FR-043 to FR-045, SC-011) and the
constitution's quality gates need contract and authorization checks. Within each phase, write the
test tasks first and confirm they fail until the implementation lands. Part A of
[quickstart.md](quickstart.md) runs without AWS; Part B needs an account and costs money, so its
tasks are grouped at the end of each story and in the final phase.

**Organization**: tasks are grouped by user story (US1–US7 in spec.md), in priority order: US1, US2
(P1), US3 (P2), US4, US5, US7 (P3), US6 (P4). The stories build one deployment, so later stories add
stacks or tighten earlier ones; each phase ends with a checkpoint that can be tested on its own.

**Field rules**: `data-model.md` is the canonical source for every setting, name, subnet, rule,
secret, environment variable, permission, queue, table, alarm and custom resource. Tasks cite it as
`data-model.md` §N (and the row or column) instead of repeating values. Research items are cited as
R1–R17.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US7 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **CDK workspace:** `infra/aws/` (`@teampulse/aws`), called `aws/` below
- **Smoke checks:** `infra/local/smoke/src/`, called `smoke/` below
- **Service Dockerfiles:** `backend/services/<service>/Dockerfile`

Run npm commands from the repository root. Node code is TypeScript run by Node's type stripping:
erasable syntax only (no enums, no parameter properties), explicit `.ts` import extensions, CDK
classes imported from submodule paths (`aws-cdk-lib/aws-ec2`), `aws-cdk-lib` itself only for core
classes (R1). Tests use `node --test` and `aws-cdk-lib/assertions`. Pin every new package exactly
(no `^`); every AWS SDK client is 3.1169.0 (R1). The bootstrap script test needs Docker (CLAUDE.md
describes `DOCKER_HOST` for the Windows machine; on macOS Docker Desktop needs nothing).

Never commit `infra/aws/cdk.out`, a secret value, an account ID or a deployment URL. Commit only when
the user asks; commit messages carry no attribution lines.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: the workspace exists, runs under Node's type stripping, and the images build for ARM64.

- [ ] T001 Create the workspace `aws/package.json` (`@teampulse/aws`, private, `"type": "module"`) with exact pins from R1: dependencies `aws-cdk-lib` 2.278.0, `constructs` 10.8.1; development dependencies `aws-cdk` 2.1149.0, `esbuild` 0.28.2, `@types/node` 26.6.6, `testcontainers` 12.2.1, and the SDK clients `@aws-sdk/client-cloudformation`, `client-secrets-manager`, `client-ecs`, `client-ec2`, `client-ecr`, `client-sqs`, `client-cloudwatch-logs`, `client-resource-groups-tagging-api` at 3.1169.0. Scripts: `synth`, `deploy`, `destroy`, `leftovers`, `verify`, `reminders` (contracts/deployer-interface.md), `test` (`node --test "test/**/*.test.ts"`), `lint` (`tsc --noEmit -p tsconfig.json`)
- [ ] T002 [P] Create `aws/tsconfig.json` extending `../../tsconfig.base.json` (include `bin`, `src`, `scripts`, `test`) and `aws/cdk.json` with `"app": "node bin/teampulse.ts"`, `"output": "cdk.out"` and the feature flags `cdk init` 2.278.0 writes for a new app (copy them from a scratch `npx cdk init app --language typescript` in the scratchpad, not the repository)
- [ ] T003 [P] Add `infra/aws` to the workspaces in the root `package.json`, add `infra/aws/cdk.out/` to `.gitignore`, then run `npm install` to update `package-lock.json`
- [ ] T004 Prove the R1 runtime choice: `aws/bin/teampulse.ts` creating an `App` with one empty `Stack`, then `npm run synth -w @teampulse/aws` succeeds. If named imports from `aws-cdk-lib` submodules fail under ESM, switch the workspace to `"type": "commonjs"` as R1 says, and record the outcome in research.md R1
- [ ] T005 [P] Change the SDK stage of each service Dockerfile to `FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build` (R3, D34) in `backend/services/identity/Dockerfile`, `habit/Dockerfile`, `tracking/Dockerfile`, `challenge/Dockerfile`, `insight/Dockerfile` and `notification/Dockerfile`
- [ ] T006 Check that the workspace change and T005 break nothing locally (quickstart A6): `docker compose build`, then `docker buildx build --platform linux/arm64 -f services/identity/Dockerfile backend` from the repository root (expect success); then `docker compose up -d --wait` and `docker compose run --rm smoke all` pass. If the gateway, dispatcher or smoke images fail `npm ci` after the lockfile change, copy `infra/aws/package.json` into their manifest lists in `infra/local/gateway/Dockerfile`, `infra/local/event-dispatcher/Dockerfile` and `infra/local/smoke/Dockerfile`

**Checkpoint**: an empty CDK app synthesizes, the services build for ARM64 and Compose still passes.

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: settings, shared files, names, the test helpers, and the network every stack sits in.

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [ ] T007 [P] Test settings in `aws/test/settings.test.ts`: `egress` defaults to `public` and rejects any value but `public` and `nat-gateway` with the message of `data-model.md` §1 `egress`; `imageTag` missing fails only when `Services` is synthesized; `schedule:<name>` must name a `schedules.json` entry and match the daily pattern; `frontendBuildPath` must contain `200.html` (`data-model.md` §1)
- [ ] T008 [P] Test the shared-file readers in `aws/test/shared-files.test.ts`: `routing.json` yields 16 rules with unique names and known targets, rejecting a duplicate name or an unknown target as the dispatcher does; `schedules.json` yields `reminder-due-daily`; `tables.json` yields the 5 tables of `data-model.md` §9 with keys, billing mode and TTL; the queue values match `infra/local/elasticmq/elasticmq.conf` (`data-model.md` §9 queues)
- [ ] T009 [P] Test the network in `aws/test/network.test.ts` for the assignment variant: the subnet ranges, route tables and default routes of `data-model.md` §4.1 (`public`, `app`, `data` rows, assignment column), no NAT Gateway, `MapPublicIpOnLaunch` false on app subnets, S3 and DynamoDB gateway endpoints routed from the app route tables only, and the three security groups exactly as `data-model.md` §4.2 (inbound and outbound), with `alb-sg`'s inbound peer being the prefix-list lookup's output (R4)

### Implementation for the foundation

- [ ] T010 [P] Implement `aws/src/settings.ts`: read and validate the context values of `data-model.md` §1, with the messages T007 expects
- [ ] T011 [P] Implement `aws/src/shared-files.ts`: read `contracts/events/routing.json`, `contracts/events/schedules.json` and `infra/local/dynamodb/tables.json` relative to the repository root, with the dispatcher's checks (unique rule names, known targets), and export the queue settings of `data-model.md` §9 with a comment pointing at `elasticmq.conf`
- [ ] T012 [P] Implement `aws/src/names.ts`: the fixed names of `data-model.md` §3, the tag `project=teampulse`, and the service catalogue of `data-model.md` §6 (name, path prefixes, Service Connect role, scaling signals, whether it has a database)
- [ ] T013 [P] Implement the test helper `aws/test/helpers.ts`: synthesize the whole app in-process with given context (default `imageTag=test`, `frontendBuildPath` = `aws/test/fixtures/frontend-build`) and return each stack's `Template`; create `aws/test/fixtures/frontend-build/200.html`
- [ ] T014 Implement the deploy-time prefix-list lookup in `aws/src/constructs/cloudfront-prefix-list.ts`: an `AwsCustomResource` calling `ec2:DescribeManagedPrefixLists` filtered on `com.amazonaws.global.cloudfront.origin-facing`, returning the ID (`data-model.md` §11 `CloudFrontPrefixList`)
- [ ] T015 Implement `aws/src/stacks/network-stack.ts` for the assignment variant (R4): VPC `10.0.0.0/16`, two AZs, subnet groups in the order `public`, `app`, `data` per `data-model.md` §4.1, `natGateways: 0`, gateway endpoints on the app subnets, the three security groups per `data-model.md` §4.2 using T014; expose the VPC, subnet selections and groups as properties
- [ ] T016 Wire `aws/bin/teampulse.ts`: settings, the `TeamPulse-Network` stack, and `Tags.of(app).add('project', 'teampulse')`; leave a marked place for the other six stacks in D30 order (R2)

**Checkpoint**: `npm test -w @teampulse/aws` passes T007–T009; `npm run synth -w @teampulse/aws` produces the network.

---

## Phase 3: User Story 1 - Deploy the whole system and use it over HTTPS (Priority: P1) 🎯 MVP

**Goal**: one command deploys repositories, images, data, the services, the bus and queues they need,
and the frontend, and the walkthrough works at the public HTTPS address.

**Independent Test**: from an empty account, `npm run deploy` then the walkthrough in a browser at
`AppUrl` (quickstart B2–B5) and the `cloud` check's steps 1–4.

### Tests for User Story 1

- [ ] T017 [P] [US1] Test the data stack in `aws/test/data.test.ts`: RDS PostgreSQL 18.6, `db.t4g.micro`, 20 GB gp3, encrypted, single-AZ, not public, in the data subnets with `db-sg`, parameter group `rds.force_ssl=1`, backup 1 day, no final snapshot; the five tables equal to `tables.json` (`data-model.md` §9 tables); the secrets of `data-model.md` §5 exist with generated values and no literal `SecretString`; `AdminPasswordSecretArn` and `DatabaseEndpoint` outputs (`data-model.md` §2)
- [ ] T018 [P] [US1] Test the services stack in `aws/test/services.test.ts`: six services named per `data-model.md` §3, each task ARM64 0.25 vCPU and 0.5 GB with image `teampulse/<service>:<imageTag>`, port 8080, container health check on `127.0.0.1:8080/health`, log group `/teampulse/services/<service>` (7 days); circuit breaker with rollback, grace period 120 s, `assignPublicIp` true; the environment and secrets of each service exactly as `data-model.md` §6.1 and §6.2; scaling per `data-model.md` §6 `Scaling signals`; Service Connect only on Habit (server `habit:8080`) and Event Tracking (client); every service depends on the `DatabaseBootstrap` resource; ALB rules per `data-model.md` §6 `Path prefixes`, each also requiring the `X-Origin-Verify` header, default action fixed 403, target groups on `/health`
- [ ] T019 [P] [US1] Test the edge in `aws/test/edge.test.ts`: the bucket blocks public access, enforces SSL and is reached only through OAC; the default behavior uses `CachingOptimized`, redirects to HTTPS and runs the SPA function on viewer request; the `/api/*` behavior uses the ALB origin over HTTP with `CachingDisabled`, `AllViewerExceptHostHeader`, all methods and the `X-Origin-Verify` custom header as a dynamic reference (R5); `BucketDeployment` invalidates `/*`; the `AppUrl` output exists
- [ ] T020 [P] [US1] Test the CloudFront Function in `aws/test/spa-rewrite.test.ts` by evaluating its source: `/` and `/habits/team` become `/200.html`; `/_app/immutable/a.js` and `/favicon.png` are unchanged (R5)
- [ ] T021 [P] [US1] Test the bootstrap script in `aws/test/db-bootstrap.test.ts` with `testcontainers` and `postgres:18.6-alpine3.24`: create a master role with `CREATEROLE` and `CREATEDB` but not superuser (as RDS); run `aws/db-bootstrap/bootstrap.sh` twice with the same passwords, then once with a changed password; assert the four databases and `<service>_svc` roles exist, each role connects only to its own database, the changed password works, and no password appears in the script's output (R7)

### Implementation for User Story 1

- [ ] T022 [P] [US1] Implement `aws/src/stacks/registry-stack.ts`: the six repositories of `data-model.md` §3 with scan on push, immutable tags, a lifecycle rule keeping the last 3 images, `emptyOnDelete` and `RemovalPolicy.DESTROY`; outputs `RepositoryUri<Service>` (`data-model.md` §2)
- [ ] T023 [P] [US1] Implement the signing key handler `aws/src/handlers/signing-key-pair.ts` (Create: generate RSA 2048 with `node:crypto`, `PutSecretValue` of the PKCS#8 private key, return the SPKI public key; Update: `GetSecretValue`, derive the public key; Delete: nothing; never log a key) and its construct `aws/src/constructs/signing-key-pair.ts`, a `Provider` whose handler role can read and write only that secret (`data-model.md` §11 `SigningKeyPair`, §8 `SigningKeyPair handler`, R8)
- [ ] T024 [US1] Implement `aws/src/stacks/data-stack.ts`: the RDS instance and parameter group per R7 (`data-model.md` §5 RDS master); the five tables from `shared-files.ts` (`data-model.md` §9); the database secrets, initial administrator and origin header secrets per `data-model.md` §5 (32 alphanumeric characters, generated names); the signing key secret with T023; outputs per `data-model.md` §2 `TeamPulse-Data`
- [ ] T025 [US1] Implement the bus and the queues in `aws/src/stacks/eventing-stack.ts`: bus `teampulse`; the queues of `data-model.md` §9 (SSE-SQS, the notification queue's visibility, receive wait, retention and redrive; the four dead-letter queues' retention); output `NotificationQueueUrl`. Routing rules, Lambdas and schedules come in US2
- [ ] T026 [P] [US1] Write `aws/db-bootstrap/bootstrap.sh` per R7: POSIX `sh`, `set -eu`, `PGSSLMODE=require`; for each of identity, habit, tracking, challenge: create the role or reset its password, grant the role to the master user, create the database if missing via `\gexec`, revoke `CONNECT` from `PUBLIC` and grant it to the role; passwords from `IDENTITY_DB_PASSWORD` and the like (`data-model.md` §5), passed to `psql` as variables, never echoed
- [ ] T027 [US1] Implement the bootstrap runner handlers `aws/src/handlers/database-bootstrap.ts` (`onEvent`: `ecs:RunTask` with the task definition, subnets, `svc-sg` and public IP setting from the event's properties; `isComplete`: `ecs:DescribeTasks` until `STOPPED`, success on exit code 0, failure with the stop reason) and the construct `aws/src/constructs/database-bootstrap.ts`: the Fargate task definition (`public.ecr.aws/docker/library/postgres:18.6-alpine3.24`, the script as command, the secrets of `data-model.md` §5 into `db-bootstrap`, a log group), a `Provider` with a 15-minute total timeout and 15 s query interval, and a custom resource whose properties include the script's hash and the secret ARNs (`data-model.md` §11 `DatabaseBootstrap`, §8 bootstrap rows)
- [ ] T028 [US1] Implement the service construct `aws/src/constructs/teampulse-service.ts`: task definition (ARM64, 256/512, container per R6 with health check and `awslogs`), environment and secrets from the catalogue (`data-model.md` §6.1, §6.2), execution role scoped to its repository, log group and secrets, a task role passed in by the stack, Fargate service per R6 (circuit breaker, grace period, `assignPublicIp` from the variant, app subnets, `svc-sg`), scaling 1–2 per `data-model.md` §6, and for public services a target group and listener rule per `data-model.md` §6 `Path prefixes` with the origin header condition
- [ ] T029 [US1] Implement `aws/src/stacks/services-stack.ts`: cluster `teampulse` with Container Insights off and the `teampulse.local` namespace; the ALB in the public subnets with `alb-sg`, listener 80 with a fixed 403 default; the `DatabaseBootstrap` (T027); the six services from T028 with task roles granting exactly the actions of `data-model.md` §8 (write the policy statements explicitly; don't use the CDK's broad `grant*` helpers, R11), each service depending on the bootstrap; the Notification log group `/teampulse/notifications` (7 days); outputs `LoadBalancerDnsName` and `ClusterName`
- [ ] T030 [P] [US1] Write the CloudFront Function source `aws/src/constructs/spa-rewrite.js` (`cloudfront-js-2.0`: rewrite a URI whose last segment has no `.` to `/200.html`), loaded by the frontend stack from the file so T020 can evaluate it
- [ ] T031 [US1] Implement `aws/src/stacks/frontend-stack.ts` per R5: the bucket, the distribution (price class 100, HTTP/2 and 3, default root `200.html`, default behavior with OAC, the function and the managed security-headers policy; `/api/*` behavior on the ALB with the origin header from the Data stack's secret as a dynamic reference), `BucketDeployment` from `frontendBuildPath` with `prune`, 512 MB and `distributionPaths: ['/*']`; outputs `AppUrl`, `DistributionId`, `BucketName`
- [ ] T032 [US1] Add the Registry, Data, Eventing, Services and Frontend stacks to `aws/bin/teampulse.ts` with the dependencies of `data-model.md` §2
- [ ] T033 [P] [US1] Implement `aws/scripts/aws.ts`: the prerequisite checks of contracts/deployer-interface.md (caller identity and region, `docker buildx`, the `CDKToolkit` stack), exit code 2 with one line per missing piece, and a reader for the stack outputs of `data-model.md` §2
- [ ] T034 [P] [US1] Implement `aws/scripts/images.ts`: compute the tag (12-character commit; with `--allow-dirty`, plus a UTC timestamp; refuse a dirty tree otherwise), ECR login, and for each service `docker buildx build --platform linux/arm64 --provenance=false -f backend/services/<service>/Dockerfile backend --push` unless `ecr:DescribeImages` already finds the tag (R2, R3)
- [ ] T035 [US1] Implement `aws/scripts/deploy.ts` (R2 steps 1–5): checks, `cdk deploy TeamPulse-Registry`, images, `npm run build -w @teampulse/ui-components -w @teampulse/web`, `cdk deploy --all -c imageTag=<tag> --require-approval never` passing through extra `-c` values, then print `AppUrl`, `DashboardUrl` when present, and the command that reads the administrator password; exit codes per contracts/deployer-interface.md
- [ ] T036 [P] [US1] Make the smoke harness read the administrator's password from `INITIAL_ADMIN_PASSWORD` when set, and from the secret file otherwise, in `smoke/identity-client.ts`
- [ ] T037 [US1] Add the named-only `cloud` check with steps 1–4 of contracts/cloud-verification.md (app over HTTPS and deep link, administrator sign-in and an authenticated `GET /api/identity/me`, setup of the two teams and the manager, the walkthrough) in `smoke/checks/cloud.ts`, registered in `smoke/registry.ts`, reading only the environment that contract lists
- [ ] T038 [US1] Implement `aws/scripts/verify.ts`: read `AppUrl`, `AdminPasswordSecretArn`, `LoadBalancerDnsName`, `ClusterName`, `DatabaseEndpoint` and `NotificationQueueUrl`; read the password from Secrets Manager; list the tasks' public addresses (ECS `ListTasks` and `DescribeTasks`, EC2 `DescribeNetworkInterfaces`); run `node infra/local/smoke/src/main.ts cloud` with the environment of contracts/cloud-verification.md; return its exit code. Never print the password
- [ ] T039 [US1] Part B: in a clean account, `npm run deploy -w @teampulse/aws` and time it; then quickstart B3–B5 and B7, and `npm run verify -w @teampulse/aws` (steps 1–4 pass). Create `specs/008-aws-deployment/validation.md` (date, commit, variant, durations and pass or fail per quickstart row; never an account ID, URL or secret) and record the results. If step 2's authenticated `GET` fails, switch the `/api/*` behavior to R5's fallback cache policy, add a test for it in `aws/test/edge.test.ts`, and record the outcome in research.md R5
- [ ] T040 [US1] Part B: quickstart B8, two Identity tasks started together against the fresh database; record the outcome in research.md R6

**Checkpoint**: the walkthrough works at the public address; the request path is fully deployed (MVP).

---

## Phase 4: User Story 2 - The event pipeline works in the cloud (Priority: P1)

**Goal**: rules from `routing.json`, the three Lambdas, the schedule, the worker's queue and the
dedicated notification log group, so a logged day produces streaks, progress, analytics and
notifications.

**Independent Test**: quickstart B6 (the `cloud` check's steps 5–7) and B9.

### Tests for User Story 2

- [ ] T041 [P] [US2] Test eventing in `aws/test/eventing.test.ts`: exactly one rule on bus `teampulse` per `routing.json` entry, named as the entry, with pattern `{source:[…], detail-type:[…]}` and the entry's targets (Lambda or the `notification` queue), and no other rule on that bus; one rule on the default bus per `schedules.json` entry with the entry's expression (or the `schedule:<name>` override) and one SQS target whose input template has slice 8's R10 shape; the notification queue policy admits each of those rules by source ARN (`data-model.md` §9)
- [ ] T042 [P] [US2] Test the consumers in `aws/test/eventing.test.ts` (same file, after T041): each of `data-model.md` §7's functions is `nodejs26.x`, ARM64, 256 MB, 30 s, outside the VPC, with async invoke 2 retries and 21600 s maximum age, its `<function>-dlq` as dead-letter queue, the environment of `data-model.md` §7 and the log group `/aws/lambda/<function>` (7 days)
- [ ] T043 [P] [US2] Test the reminder message in `aws/test/reminder-message.test.ts`: the body `aws/scripts/reminders.ts` builds for a given id, date, account and region equals the scheduled rule's input template from the synthesized Eventing stack rendered with the same values (contracts/cloud-verification.md, "The reminder message")

### Implementation for User Story 2

- [ ] T044 [US2] Implement the consumer construct `aws/src/constructs/consumer-function.ts` per R10: `NodejsFunction` from `backend/lambdas/<function>/src/handler.ts`, export `handler`, `projectRoot` the repository root, `depsLockFilePath` the root `package-lock.json`, runtime `nodejs26.x` (or `new Runtime('nodejs26.x', RuntimeFamily.NODEJS)` if 2.278.0 lacks the constant, R1), ARM64, ESM output, target `node26`, source maps, the `createRequire` banner, nothing external, environment per `data-model.md` §7, async invoke and dead-letter queue, explicit log group, and the role permissions of `data-model.md` §8 `<function>` rows written as explicit statements
- [ ] T045 [US2] Add to `aws/src/stacks/eventing-stack.ts` the three consumers (T044) and one rule per `routing.json` entry from `shared-files.ts`, with `LambdaFunction` or `SqsQueue` targets (R10)
- [ ] T046 [US2] Add the scheduled rules to `aws/src/stacks/eventing-stack.ts`: one per `schedules.json` entry on the default bus, the expression from the entry or the `schedule:<name>` context (`data-model.md` §1), and an `SqsQueue` target whose message is slice 8's R10 transformer built with `RuleTargetInput.fromObject` and `EventField.fromPath`
- [ ] T047 [US2] Implement `aws/scripts/reminders.ts` (contracts/deployer-interface.md, `reminders`): parse `--date` and `--schedule`, build the message with an exported function (used by T043 and the `cloud` check), and send it to `NotificationQueueUrl`
- [ ] T048 [P] [US2] Add `@aws-sdk/client-cloudwatch-logs` 3.1169.0 to `infra/local/smoke/package.json` and implement `smoke/cloud-logs.ts`: find notification entries for a user in `NOTIFICATION_LOG_GROUP` with `FilterLogEvents`, polling until a deadline, and confirm a `notificationId` appears in no `/teampulse/services/*` group; validate entries against `contracts/notifications/notification-entry.schema.json` with `smoke/event-schema.ts`
- [ ] T049 [US2] Add steps 5–7 of contracts/cloud-verification.md (pipeline timings, notification entries, reminder run through the T047 message builder) to `smoke/checks/cloud.ts`
- [ ] T050 [US2] Part B: `npm run deploy` (only Eventing changes), `npm run verify -w @teampulse/aws` (steps 1–7 pass), and quickstart B9 (an invalid event reaches each consumer's dead-letter queue); record the results in `specs/008-aws-deployment/validation.md`

**Checkpoint**: the whole event flow runs in AWS; US1 still passes.

---

## Phase 5: User Story 3 - Only the front door is reachable, and privacy holds (Priority: P2)

**Goal**: NACLs, exact least privilege, no secret anywhere it shouldn't be, and probes that prove the
front-door-only boundary and the manager refusal in the cloud.

**Independent Test**: quickstart A2 and A5 (IAM, secrets and network tests), then B6 steps 8–10,
B13 and B14.

### Tests for User Story 3

- [ ] T051 [P] [US3] Extend `aws/test/network.test.ts` with the NACLs of `data-model.md` §4.3: `nacl-app` on both app subnets and `nacl-data` on both data subnets in the assignment variant, every entry with its number, action, protocol, ports and CIDR, and no other entries
- [ ] T052 [P] [US3] Test roles in `aws/test/iam.test.ts`: every execution, task and Lambda role's statements equal `data-model.md` §8 action by action and resource by resource (Identity's task role has no policy); the only `Resource: "*"` statements are the listed exceptions of R11 (`ecr:GetAuthorizationToken`, `ec2:DescribeManagedPrefixLists`, `ecs:DescribeTasks` with its `ecs:cluster` condition, and the CDK's own handlers); no role has `logs:GetLogEvents`, `logs:FilterLogEvents` or `logs:StartQuery` on `/teampulse/notifications`
- [ ] T053 [P] [US3] Test secrets in `aws/test/secrets.test.ts` over every synthesized template: no `SecretString` literal, no `-----BEGIN` block, no value from a `GenerateSecretString` template; every container secret is an ECS secret by ARN; the origin header appears only as `{{resolve:secretsmanager:…}}`; no output holds a secret (`data-model.md` §5)

### Implementation for User Story 3

- [ ] T054 [US3] Add the NACLs of `data-model.md` §4.3 to `aws/src/stacks/network-stack.ts`: `nacl-data` in both variants, `nacl-app` in the assignment variant only, with the entries in their rule numbers
- [ ] T055 [US3] Make every role pass T052: replace any `grant*` helper whose actions exceed `data-model.md` §8 with explicit statements in `aws/src/constructs/teampulse-service.ts`, `consumer-function.ts`, `database-bootstrap.ts`, `signing-key-pair.ts` and `aws/src/stacks/services-stack.ts`, and record any exception the CDK forces in research.md R11
- [ ] T056 [US3] Add steps 8–10 of contracts/cloud-verification.md (manager refusal, the ALB and task-address probes with a 5 s timeout, the database endpoint resolving only into `10.0.4.0/23`) to `smoke/checks/cloud.ts`
- [ ] T057 [US3] Part B: `npm run deploy`, `npm run verify -w @teampulse/aws` (steps 1–10 pass), then quickstart B13 and B14 in the console; record the results in `specs/008-aws-deployment/validation.md`

**Checkpoint**: the security boundary is tested in CI and proven in the deployment.

---

## Phase 6: User Story 4 - Operators see health, failures and alarms in one place (Priority: P3)

**Goal**: the metric filters, the task-stop rule, ten alarms, one dashboard and the saved correlation
query.

**Independent Test**: quickstart B10–B12.

### Tests for User Story 4

- [ ] T058 [P] [US4] Test monitoring in `aws/test/monitoring.test.ts`: exactly ten alarms, each with the metric, statistic, period, threshold and evaluation of `data-model.md` §10 and `TreatMissingData: notBreaching`; the `AuthFailures` metric filter on each of the five public services' log groups with pattern `{ $.eventName = "auth_failed" }`; the task-stop rule on the default bus matching `STOPPED` with stop code `EssentialContainerExited` or `TaskFailedToStart` for cluster `teampulse`, targeting `/teampulse/ecs/task-stops`, and its `ServiceRestarts` filter; the dashboard has a widget per alarm; the saved query covers the service, Lambda and notification log groups; every log group has 7-day retention (R12)

### Implementation for User Story 4

- [ ] T059 [US4] Implement `aws/src/stacks/monitoring-stack.ts` per R12 and `data-model.md` §10: metric filters, the task-stop rule and its log group (with the log resource policy EventBridge needs), the ten alarms named per `data-model.md` §3, the `TeamPulse` dashboard (one row per alarm kind, ECS CPU and memory per service, Lambda invocations and durations), the Logs Insights query definition "Follow a correlation ID", and the `DashboardUrl` output; add the stack to `aws/bin/teampulse.ts` after Services and Eventing
- [ ] T060 [US4] Part B: deploy, then provoke each alarm (quickstart B10), follow one correlation ID with the saved query (B11) and check the log groups (B12); record each command that provoked an alarm for the guide (T066), and the times in `specs/008-aws-deployment/validation.md`

**Checkpoint**: every alarm has been seen to fire and clear.

---

## Phase 7: User Story 5 - Tear it down and bring it back (Priority: P3)

**Goal**: teardown that leaves nothing billable, proven by a leftovers report, and redeploys that
keep secrets and data and roll back on a failing service.

**Independent Test**: quickstart B15, B17 and B18.

### Tests for User Story 5

- [ ] T061 [P] [US5] Test hygiene in `aws/test/hygiene.test.ts`: every taggable resource in every stack carries `project=teampulse`; no resource has a `Retain` or `Snapshot` deletion or update-replace policy; the repositories empty on delete; the bucket auto-deletes objects; every log group the app declares has a removal policy of delete (`data-model.md` §12)

### Implementation for User Story 5

- [ ] T062 [P] [US5] Implement `aws/scripts/leftovers.ts` per R13 and contracts/deployer-interface.md: the Resource Groups Tagging API for `project=teampulse`, plus load balancers, NAT gateways, public IPv4 addresses, RDS instances and snapshots, `teampulse/*` repositories, `teampulse-*` buckets and `/teampulse/*` and `/aws/lambda/TeamPulse-*` log groups in the region; report `CDKToolkit` on its own line; exit 1 if anything else is listed
- [ ] T063 [US5] Implement `aws/scripts/destroy.ts`: `cdk destroy --all --force`, delete the remaining `/aws/lambda/TeamPulse-*` log groups, then run `leftovers` and return its exit code
- [ ] T064 [US5] Fix whatever T061 finds in the stacks (removal policies, tags on resources the `Tags` aspect misses)
- [ ] T065 [US5] Part B: quickstart B15 (a one-service change redeploys only that service; a crashing image rolls back by itself), B17 (`npm run destroy` exits 0) and B18 (a second full deploy, verify and destroy cycle from the same commit; the administrator password differs); record the results in `specs/008-aws-deployment/validation.md`

**Checkpoint**: two full cycles done; the account holds nothing but `CDKToolkit`.

---

## Phase 8: User Story 7 - An evaluator understands the cloud deployment (Priority: P3)

**Goal**: the deployment guide, the screenshot checklist and screenshots, the README section and a
network diagram that matches what is deployed.

**Independent Test**: a reader with no AWS access answers Story 7's questions from the documents.

- [ ] T066 [P] [US7] Write `docs/deployment/aws.md` per R16: prerequisites, one-time preparation (`npx cdk bootstrap` from `infra/aws`, the account limits and CloudFront account verification of R16), deploy, the administrator password command (contracts/deployer-interface.md, `AdminPasswordSecretArn`), verify, a reminder run, "Provoking each alarm" (from T060), the operators' read access to `/teampulse/notifications` (the account's own IAM principals; no product role, slice 8 FR-023), teardown and leftovers, the cost table of system design 9.3, the production variant (`-c egress=nat-gateway`, not deployed), and troubleshooting (a missing image tag, a failed bootstrap and where its log is, two Identity tasks for B8)
- [ ] T067 [P] [US7] Write `docs/deployment/screenshots/README.md`: one line per screenshot of Story 7 scenario 3, naming the console page and what it must show (VPC and subnets, route tables, security groups, NACLs, gateway endpoints, ALB listener rules and target health, CloudFront behaviors and origins, ECS services and scaling, ECR repositories and scan results, RDS settings, DynamoDB tables, the bus and rules, the Lambdas' configuration, the queues, Secrets Manager (names only), IAM roles, log groups, the dashboard, the alarms, and the running app)
- [ ] T068 [P] [US7] Add a "Cloud deployment" section to `README.md`: the stand-in mapping of system design 9.1, a diagram link, the guide, the screenshots, cost and the deploy-then-destroy policy (FR-047)
- [ ] T069 [P] [US7] Update `docs/architecture/aws-architecture.drawio`: `rt-public-a` and `rt-public-b`, the stack boundaries of D30, and the NACL and security group labels of `data-model.md` §4; check every subnet, route, gateway, endpoint and group it draws against a deployment (Story 7 scenario 4)
- [ ] T070 [US7] Part B: capture the screenshots on the checklist into `docs/deployment/screenshots/`, with account IDs, ARNs with account IDs and the CloudFront domain blurred (FR-046)

**Checkpoint**: the documentation deliverables are complete.

---

## Phase 9: User Story 6 - The production network variant from the same definition (Priority: P4)

**Goal**: `-c egress=nat-gateway` produces the private app tier with one NAT Gateway; nothing else
differs.

**Independent Test**: quickstart A3 and A4.

### Tests for User Story 6

- [ ] T071 [P] [US6] Extend `aws/test/network.test.ts` and `aws/test/services.test.ts` for `egress=nat-gateway`: one NAT Gateway in the first public subnet, the app route tables' default route through it, no `nacl-app` (default NACL), `assignPublicIp` false on every service and on the bootstrap task; and a diff of both variants' templates shows only the differences of system design 9.2's comparison table (Story 6 #2)

### Implementation for User Story 6

- [ ] T072 [US6] Add the production variant to `aws/src/stacks/network-stack.ts` (app subnets `PRIVATE_WITH_EGRESS`, `natGateways: 1` in the public group, no `nacl-app`), and pass the variant to `services-stack.ts` and `database-bootstrap.ts` for `assignPublicIp` (R4, `data-model.md` §4.1 production column)

**Checkpoint**: both variants synthesize and are tested; only the assignment variant is deployed.

---

## Phase 10: Polish & cross-cutting concerns

**Purpose**: CI, the repository's guidance, and the end-to-end validation.

- [ ] T073 Add to the Node job of `.github/workflows/ci.yml`, after `npm test`: `npm run synth -w @teampulse/aws` and `npm run synth -w @teampulse/aws -- -c egress=nat-gateway`, with no AWS credentials (FR-044, R14)
- [ ] T074 [P] Update `CLAUDE.md`: slice 9's status paragraph (what is built), the commands (`npm run synth|deploy|destroy|leftovers|verify|reminders -w @teampulse/aws`, the `cloud` smoke check, the Dockerfiles' `$BUILDPLATFORM`), the workspace list (`@teampulse/aws`), and an "AWS deployment slice additions" entry with the versions of R1 (FR-049)
- [ ] T075 [P] Update `specs/008-aws-deployment/research.md` with anything implementation changed (R1 import style, R5 `Authorization` outcome, R6 concurrent start, R11 exceptions)
- [ ] T076 Run quickstart Part A in full (A1–A6) from `infra/aws/` and the repository root, fix any failure, and record the result in `specs/008-aws-deployment/validation.md`
- [ ] T077 Run quickstart Part B in full, B1–B19, on one day: deploy, verify, the alarms, screenshots and the demo recording, destroy, the second cycle, and the cost check (SC-001 to SC-010); destroy at the end and confirm `leftovers` exits 0; record every row's result and the measured SC values in `specs/008-aws-deployment/validation.md`

---

## Dependencies & execution order

### Phase dependencies

- **Setup (Phase 1)**: none. T004 decides how every later Node file is written, so finish it first.
- **Foundational (Phase 2)**: after Setup. Blocks every story.
- **US1 (Phase 3)**: after Foundational. The MVP.
- **US2 (Phase 4)**: after US1's Eventing stack (T025) and Services stack (T029), because the Lambdas
  and rules join the bus and queues created there.
- **US3 (Phase 5)**: after US1 (the roles exist); its tests can be written alongside US1.
- **US4 (Phase 6)**: after US1 and US2 (it alarms on their resources).
- **US5 (Phase 7)**: after US1; its tests anytime after Foundational.
- **US7 (Phase 8)**: T066–T069 can start once US1 is implemented; T070 needs a full deployment
  (after US4).
- **US6 (Phase 9)**: after Foundational and T029; independent of the others.
- **Polish (Phase 10)**: after all stories.

### User story dependencies

- **US1** depends on no other story.
- **US2, US3, US4, US5** extend the stacks US1 creates.
- **US6** changes only the network stack and the variant switch.
- **US7** documents the others.

### Within each story

- Tests before implementation; confirm they fail first.
- Constructs before the stacks that use them; stacks before `bin/teampulse.ts` wiring.
- Part B tasks last in each story, and only when the deployer chooses to spend the money.

### Parallel opportunities

- Setup: T002, T003 and T005 together.
- Foundational: T007–T009 together; T010–T013 together.
- US1: T017–T021 together; T022, T023, T026, T030, T033, T034 and T036 together.
- US2: T041–T043 together; T048 alongside T044–T047.
- US3: T051–T053 together.
- US7: T066–T069 together.
- US6 can run alongside US2–US5 once T029 exists.

---

## Parallel example: User Story 1

```bash
# Tests for User Story 1, together:
Task: "Test the data stack in aws/test/data.test.ts"
Task: "Test the services stack in aws/test/services.test.ts"
Task: "Test the edge in aws/test/edge.test.ts"
Task: "Test the CloudFront Function in aws/test/spa-rewrite.test.ts"
Task: "Test the bootstrap script in aws/test/db-bootstrap.test.ts"

# Independent pieces, together:
Task: "Implement aws/src/stacks/registry-stack.ts"
Task: "Implement the signing key handler and construct"
Task: "Write aws/db-bootstrap/bootstrap.sh"
Task: "Write aws/src/constructs/spa-rewrite.js"
Task: "Implement aws/scripts/aws.ts"
Task: "Implement aws/scripts/images.ts"
Task: "Read INITIAL_ADMIN_PASSWORD in smoke/identity-client.ts"
```

---

## Implementation strategy

### MVP first (User Story 1 only)

1. Phase 1 (prove the type-stripped CDK app, T004) and Phase 2.
2. Phase 3: deploy, walk through, `verify` steps 1–4.
3. **Stop and validate**: the request path works at the public address. Destroy if you're pausing.

### Incremental delivery

1. US1: the app runs in AWS.
2. US2: the event pipeline, the full walkthrough with streaks, analytics and notifications.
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
- No service, Lambda or worker code changes in this slice beyond configuration and the Dockerfiles'
  build stage. If a task seems to need one, stop and record it in research.md first (Principle V).
- Never paste a secret, an account ID or a deployment URL into the repository, a commit message or
  a log line.
