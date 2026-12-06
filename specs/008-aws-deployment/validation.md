# Validation: AWS Deployment

Results of [quickstart.md](quickstart.md). Part A needs no AWS account. Part B runs in an AWS account
and is the deployer's to run: fill in its rows as each step is done. Account IDs, ARNs, URLs and
secret values are never recorded here.

## Part A: without AWS

Run on 2026-12-05, macOS (Apple silicon), Node 25.5.0.

| # | Result | Notes |
|---|---|---|
| A1 | pass | `npm run build` and `npm run lint` exit 0 for every workspace, `@teampulse/aws` and `@teampulse/smoke` included |
| A2 | pass | 131 of 131 tests pass: settings, shared files, doc comments, network, data, edge, SPA rewrite, events, monitoring, the six services and three consumers built alone, IAM, secrets, hygiene, routing parity, both variants, the reminder message, the scripts, and `test/db-bootstrap.test.ts` against `postgres:18.6-alpine3.24`. The bootstrap test found a bug, fixed in `bootstrap.sh`: on PostgreSQL 16 and later, a non-superuser master's automatic membership in a role it creates has `SET FALSE`, so `CREATE DATABASE … OWNER` failed with "must be able to SET ROLE". The script now grants itself the role `WITH SET TRUE` first (research R7). The test also requires passwords on TCP, as RDS does, because the image trusts loopback connections |
| A3 | pass | `npm run synth` succeeds for `egress=public` and `egress=nat-gateway`; the three Lambdas and the two custom-resource handlers bundle |
| A4 | pass | `-c egress=private` exits 1 with `egress must be "public" or "nat-gateway"` |
| A5 | pass | no `BEGIN … PRIVATE KEY` and no `"SecretString"` in `infra/aws/cdk.out` |
| A6 | pass | `docker compose up -d --wait --build` brings every service up healthy, and `docker compose run --rm smoke all` passes every check. `docker buildx build --platform linux/arm64` and `--platform linux/amd64` of the Identity Dockerfile both succeed; the SDK stage runs on the build platform in both. See the A6 note below |

A6 note. On Docker Desktop for macOS, the first start failed for a reason that predates this slice. The
Postgres entrypoint runs an init script that bash's `[ -x ]` reports as executable, and sources the
others. Over Docker Desktop's file sharing, `[ -x ]` reports `infra/local/postgres/init/01-service-databases.sh`
(mode 644) as executable, so the entrypoint tried to run it. That run failed with `bad interpreter:
Permission denied`, so no service role or database was created, and identity, habit, tracking and
challenge failed password authentication. The script is now mode 755 in git: it is run, as its
`#!/bin/sh` line expects, on every platform. Under WSL, `/mnt/c` shows every file as executable, which is
why slices 2 to 8 never hit this.

## Part B: in an AWS account

Not run yet. Record each row of quickstart Part B, B1 to B19, with the measured values for SC-001
to SC-010:
- the first deployment's duration;
- the p95 timings of the `cloud` check;
- each alarm's time to ALARM and back to OK;
- the cost check;
- the `leftovers` result after `destroy`.

Region: `ap-south-1` (Mumbai). Checked first: PostgreSQL 18.6 and `db.t4g.micro` are offered, the
Fargate On-Demand vCPU quota is 8, and `CDKToolkit` is bootstrapped (version 34).

| # | Result | Notes |
|---|---|---|
| B1 | pass | 2026-12-06: `leftovers` exits 0 with only `CDKToolkit`. The first run listed another project's manual MySQL snapshot and exited 1, so `leftovers` now counts only TeamPulse's RDS snapshots (tagged `project=teampulse` or taken from a `teampulse-*` instance; covered in `test/scripts.test.ts`) |
| B2 | blocked (CloudFront) | Attempt 1 (commit `b5a0b4b`): `TeamPulse-Data` failed at `Custom::SigningKeyPair` with `client.send is not a function` and rolled back. The custom-resource handlers took their SDK client as a defaulted second parameter, and Lambda passes its context object there, so the default never applied. `DatabaseBootstrap` had the same defect. Both entry points now take only the event, and `test/handlers.test.ts` covers them with stand-in clients. Attempt 2 (`e774ec8`): Data and Eventing created; `TeamPulse-Services` failed at `AWS::ECS::Cluster` with "ECS Service Linked Role is not ready": the account's first ECS use, during which AWS created `AWSServiceRoleForECS`. The guide's one-time preparation now creates that role first. Attempt 3 (13 min 21 s): Services (six services at 1/1, `DatabaseBootstrap` succeeded) and Monitoring created; `TeamPulse-Frontend` refused with "Your account must be verified before you can add new CloudFront resources" (a new account, the guide's one-time preparation step 3). Support case opened; Frontend pending |
| B3–B6 | – | – |
| B7 | pass | 2026-12-06, image tag `e774ec8bfb2f`: each of the six task definitions runs `teampulse/<service>:e774ec8bfb2f`, 0.25 vCPU / 512 MB, ARM64, built from `backend/services/<service>/Dockerfile`, the file `compose.yaml` builds. Configuration only as environment names (no value holds a private key, password or secret) and Secrets Manager ARNs: Identity's database password, signing key and initial administrator password; Habit's, Tracking's and Challenge's database passwords; none for Insight and Notification. A gitleaks v8.30.1 `dir` scan of the Identity image's `/app` found no leaks |
| B8 | pass, with a caveat | 2026-12-06: one `run-task --count 2` of `teampulse-identity:2`; both tasks RUNNING and HEALTHY. The migration set was applied once, by the service's own first task at deploy time (`Applying migration '20261126124924_InitialIdentitySchema'`), and one initial administrator created. Both extra tasks logged `No migrations were applied. The database is already up to date.` and created no administrator. Caveat: the service's task had already migrated the database, so the two tasks didn't race on an empty schema (they reached the migration step 14 s apart). To exercise the race itself, repeat on the second deployment (B18) with Identity scaled to 0 before its first task starts |
| B9 | pass | 2026-12-06: `aws events put-events` at 07:00:01Z with source `teampulse.tracking`, detail-type `ActivityLogged` and detail `{}`. The event reached `streak-processor-dlq` and `challenge-processor-dlq` within 10 s and `analytics-aggregator-dlq` and `notification-dlq` within 43 s (each consumer rejects the envelope without retrying). Alarms in ALARM: `teampulse-dlq-notification` after 2 min 14 s, `-challenge-processor` 2 min 16 s, `-analytics-aggregator` 2 min 28 s, `-streak-processor` 3 min 16 s. `teampulse-lambda-errors` stayed OK, because the consumers dead-letter an invalid envelope without failing the invocation |
| B10 | 5 of 7 alarms pass; 3 wait for the app | 2026-12-06, time to ALARM and back to OK. `teampulse-service-restarts`: a task started with `Auth__PublicKeyPem=invalid` stopped with `EssentialContainerExited`, exit code 1, at 07:04:34Z; ALARM at 07:05:37Z (1 min 3 s). `teampulse-lambda-errors`: `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` removed from `analytics-aggregator` by hand, then a valid `ActivityLogged` for made-up IDs put on the bus at 07:05:46Z; `MissingSettingError` at 07:05:49Z, ALARM at 07:06:16Z (30 s); the setting restored with the CLI at 07:06:35Z, the retry succeeded, OK at 07:11:16Z. `teampulse-notification-queue-depth`: the worker scaled to 0, 100 `reminders` runs by 07:06:42Z; ALARM at 07:14:09Z (7 min 27 s, two 5-minute periods at ≥ 100); worker back to 1 at 07:14:30Z. The four dead-letter alarms (B9): queues purged at 07:05:08Z, OK between 07:07:14Z and 07:08:16Z. `teampulse-auth-failures`, `teampulse-alb-latency-p95` and `teampulse-api-5xx` need requests through CloudFront, so they wait for the Frontend stack. The guide's `exit-now` command override never stopped the task (the `ENTRYPOINT` turns it into ignored arguments); the guide now uses the invalid key |
| B11 | – | – |
| B12 | pass, one exception; notification part pending | 2026-12-06: 7-day retention on all nine `/teampulse/*` groups (six services, `notifications`, `db-bootstrap`, `ecs/task-stops`), the three consumers' `/aws/lambda/<function>` groups and the six provider and handler groups TeamPulse creates. The exception: `/aws/lambda/TeamPulse-Network-CustomVpcRestrictDefaultSGCustom-…`, the log group of the CDK's own handler that restricts the VPC's default security group, has no retention, because Lambda creates it and the CDK offers no setting for it. It holds nothing (0 bytes), and `destroy` deletes every `/aws/lambda/TeamPulse-*` group. Whether notification entries appear only in `/teampulse/notifications` needs members and a reminder run, so it waits for the app |
| B13 | pass; Frontend's CDK handlers to recheck | 2026-12-06: the 27 `TeamPulse-*` roles' inline and attached policies, read with the CLI, match data-model.md section 8 statement for statement. Six execution roles: pull from their own repository, `ecr:GetAuthorizationToken` on `*`, write to their own log group, read only their own secrets (none for Insight and Notification). Task roles: Identity's has no policy; Habit `events:PutEvents` on the bus; Tracking and Challenge that plus `GetItem`/`Query` on their table; Insight `GetItem`/`Query` on its two tables; Notification receive/delete/visibility on `notification`, send on `notification-dlq`, its five item actions on `notification-reminders`, write on `/teampulse/notifications`. The three consumer roles: their log group, their tables, their dead-letter queue, and `events:PutEvents` only for `streak-processor` and `challenge-processor`. `db-bootstrap`: execution role with its log group and the five database secrets and no ECR pull, task role empty. `SigningKeyPair` handler: get and put on the signing-key secret. Bootstrap runner: `ecs:RunTask` on the bootstrap task definition (cluster condition), `ecs:DescribeTasks` on `task/teampulse/*`, `iam:PassRole` on its two roles. The prefix-list lookup: `ec2:DescribeManagedPrefixLists` on `*`. The CDK's own roles (the Provider frameworks, the waiter state machine, the default security group restriction, and the `AwsCustomResource` singleton's `AWSLambdaBasicExecutionRole`) keep what the CDK gives them, as section 8 allows. The Frontend stack's handler roles (`BucketDeployment`, `autoDeleteObjects`) are not deployed yet |
| B14 | pass for six stacks; Frontend to recheck | 2026-12-06: eight secrets, names and descriptions only read (the initial administrator, four database logins, the master login generated by the CDK, the signing key and the `X-Origin-Verify` value). The task definitions take secrets only as `valueFrom` ARNs, and no environment value holds a key, password or secret (B7). The outputs of Registry, Network, Data, Eventing, Services and Monitoring hold names, IDs, URLs, ARNs and the signing key's public half (`PublicKeyPem`, configuration by design, D5), and no secret value. Recheck `TeamPulse-Frontend`'s outputs once CloudFront is allowed |
| B15–B19 | – | – |
