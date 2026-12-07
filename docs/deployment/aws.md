# Deploying TeamPulse to AWS

This guide deploys the whole of TeamPulse to one AWS account and region with the AWS CDK app in
[`infra/aws/`](../../infra/aws), checks it, and removes it again. The design is in
[system design section 9.2](../architecture/system-design.md) and the network diagram in
[`aws-architecture.drawio`](../architecture/aws-architecture.drawio). Console screenshots of a
deployment are in [`screenshots/`](screenshots/README.md).

**Deploy, verify, record, destroy.** A running deployment costs about $3.3–3.8 a day (see
[Cost](#cost)). Destroy it as soon as you are done.

Every command runs from the repository root unless it says otherwise.

## Prerequisites

- An AWS account and a region, with credentials in the shell: `AWS_PROFILE` (or the `AWS_*`
  variables) and `AWS_REGION`. The examples use `ap-south-1` (Mumbai), the region TeamPulse was
  deployed to; any region with PostgreSQL 18.6, Fargate on ARM64 and `nodejs26.x` works.
- AWS CLI v2. `aws sts get-caller-identity` must succeed.
- Docker with `buildx`, running. The images are built for `linux/arm64`. The SDK stage of each
  Dockerfile runs on the build machine's own platform (`--platform=$BUILDPLATFORM`), so an x86
  machine builds them without emulation.
- Node.js 26 and `npm ci` done.
- A clean working tree. The image tag is the commit. `deploy` refuses uncommitted changes unless you
  pass `--allow-dirty`, which adds a UTC timestamp to the tag.

## One-time preparation

1. **Bootstrap the CDK** once per account and region:

   ```sh
   cd infra/aws && npx cdk bootstrap && cd ../..
   ```

   This creates the `CDKToolkit` stack. `leftovers` reports it on its own line as account
   preparation, not as a leftover.
2. **Check the account limits** (Service Quotas):
   - Fargate On-Demand vCPU: at least 4. Six tasks use 1.5 vCPU, and up to 3 while they scale or
     deploy.
   - Lambda concurrency: the default 10 of a new account is enough.
3. **ECS on a new account.** If the account has never used ECS, create its service-linked role
   first. Otherwise the cluster can fail with "ECS Service Linked Role is not ready":

   ```sh
   aws iam create-service-linked-role --aws-service-name ecs.amazonaws.com
   ```

   An error saying the role already exists means there is nothing to do.
4. **CloudFront on a new account** (only with `-c edge=cloudfront`). AWS can refuse
   `CreateDistribution` on a new account until it has verified the account. The
   `TeamPulse-Frontend` stack then fails with an error saying the account must be verified. Open a
   support case ("Account and billing", CloudFront), wait for the answer, and run `deploy` again.
   The default edge, `alb`, needs no CloudFront (see [The edge](#the-edge)).

## Deploy

```sh
npm run deploy -w @teampulse/aws
```

It runs these steps in order, and stops at the first failure with exit code 1, naming the step:

1. Checks the credentials, the region, `docker buildx` and the `CDKToolkit` stack (exit code 2, one
   line per missing piece).
2. Builds the component library and the app with `TEAMPULSE_VERSION=<tag>`, so the same commit
   builds identical files and an unchanged frontend isn't uploaded again.
3. Deploys `TeamPulse-Registry`, the six ECR repositories.
4. Builds and pushes the six service images, skipping any tag a repository already holds.
5. Deploys every stack with `-c imageTag=<tag>`: Network, Data, Eventing, Services, Frontend and
   Monitoring.

At the end it prints the app's URL, the dashboard's URL and the command that prints the
administrator's password.

A first deployment takes about 30–40 minutes. RDS takes the longest, and CloudFront too with
`-c edge=cloudfront`. Options go after
`--`:

| Option | Effect |
|---|---|
| `--allow-dirty` | Deploy uncommitted changes under `<commit>-<yyyyMMddHHmmss>` |
| `-c egress=nat-gateway` | The production network variant (see [below](#the-production-variant)) |
| `-c edge=cloudfront` | The production edge: CloudFront in front of S3 and the ALB, over HTTPS (see [The edge](#the-edge)) |
| `-c schedule:reminder-due-daily='cron(0 9 * * ? *)'` | Another daily time for the reminder schedule |
| `-c lambdaRuntime=nodejs24.x` | The fallback runtime, if `nodejs26.x` isn't offered in the region |

Synthesis alone needs no credentials: `npm run synth -w @teampulse/aws`. CI runs it for both network
variants.

### The administrator's password

The initial administrator is `admin@teampulse.local`. Its password is generated at the first
deployment and kept in Secrets Manager. `deploy` prints the command, which takes the
`AdminPasswordSecretArn` output of `TeamPulse-Data`:

```sh
aws secretsmanager get-secret-value --secret-id <AdminPasswordSecretArn> --query SecretString --output text
```

The password stays the same across redeployments and changes only when the stacks are destroyed and
deployed again.

## Verify

```sh
npm run verify -w @teampulse/aws
```

It reads the stack outputs, the administrator's password and the tasks' public addresses. Then it
runs the `cloud` smoke check (`infra/local/smoke`) against the deployment, through its public
endpoints only. Each step prints `PASS` or `FAIL`:

1. The app over the edge, a deep link included: HTTP with the ALB as the edge, HTTPS behind
   CloudFront.
2. The administrator signs in, and an authenticated `GET` passes through the edge.
3. Two new teams, `Cloud <run>` and `Cloud solo <run>`, with members and a manager.
4. The walkthrough: create a habit, log it done, then missed, then done again, complete it, and
   read the history. The p95 of these requests must be under 2 s.
5. The pipeline: each member's streak, challenge progress, `first-step` badge and own analytics,
   with a p95 under 10 s. The team leaderboard and team analytics follow, and the solo team's
   figures stay withheld.
6. Notification entries in `/teampulse/notifications` and in no service log group.
7. A reminder run.
8. The manager is refused every individual read.
9. Direct calls to the ALB and to the tasks are refused.
10. The database resolves only to private addresses.

`CLOUD_PIPELINE_MEMBERS=20 npm run verify -w @teampulse/aws` runs step 5 with more members. The
default is 10 and the minimum 3.

## A reminder run

Reminders go out daily at 17:00 UTC. To send one now for a chosen day:

```sh
npm run reminders -w @teampulse/aws -- --date 2026-12-04
```

It sends the scheduled rule's message for that day to the `notification` queue, with a new ID, which
it prints as the correlation ID. Each member with an active habit and no entry for that day gets one
`reminder` entry in `/teampulse/notifications`.

## Monitoring

The dashboard `TeamPulse` (the `DashboardUrl` output) shows the ten alarms, each service's CPU and
memory, and the Lambdas' invocations and durations. All alarms treat missing data as not breaching,
so an idle deployment stays green.

To follow one request across the services, the Lambdas and the worker, open CloudWatch Logs Insights
and run the saved query **Follow a correlation ID**. Replace the placeholder with the
`X-Correlation-ID` that a response returned.

### Provoking each alarm

Each command below should turn its alarm to ALARM within 10 minutes, and the alarm should return to
OK once the condition clears. The measured timings are recorded in
`specs/008-aws-deployment/validation.md` after the cloud validation run. `APP` is the `AppUrl`
output.

| Alarm | How to provoke it |
|---|---|
| `teampulse-auth-failures` | 25 failed sign-ins for addresses nobody holds, so the administrator's own sign-in is never throttled: `for i in $(seq 25); do curl -s -o /dev/null -X POST "$APP/api/identity/sessions" -H 'Content-Type: application/json' -d "{\"email\":\"nobody-$i@teampulse.example\",\"password\":\"wrong password\"}"; done` |
| `teampulse-alb-latency-p95` | Sign-in hashing is deliberately slow, and a 0.25 vCPU task queues it. For six minutes, 20 sign-ins at a time: `seq 1200 \| xargs -P 20 -I{} curl -s -o /dev/null -X POST "$APP/api/identity/sessions" -H 'Content-Type: application/json' -d '{"email":"nobody-{}@teampulse.example","password":"wrong password"}'`. Every answer is a 401, so `teampulse-api-5xx` stays OK |
| `teampulse-api-5xx` | Save Insight's task policy, then delete it: `ROLE=$(aws iam list-roles --query "Roles[?starts_with(RoleName,'TeamPulse-Services-InsightPermissionsRolesTaskRole')].RoleName" --output text)`, `POLICY=$(aws iam list-role-policies --role-name $ROLE --query 'PolicyNames[0]' --output text)`, `aws iam get-role-policy --role-name $ROLE --policy-name $POLICY --query PolicyDocument > insight-policy.json`, `aws iam delete-role-policy --role-name $ROLE --policy-name $POLICY`. Then call `GET $APP/api/insights/me?today=…&from=…&to=…` as a member, 20 times every 15 seconds: the calls answer 503 once IAM applies the change, which took about 4.5 minutes. Restore at once with `aws iam put-role-policy --role-name $ROLE --policy-name $POLICY --policy-document file://insight-policy.json` (or `npm run deploy -w @teampulse/aws`) |
| `teampulse-notification-queue-depth` | `aws ecs update-service --cluster teampulse --service notification --desired-count 0`, then `for i in $(seq 100); do npm run reminders -w @teampulse/aws -- --date 2026-12-04; done`. Scale back to 1 afterwards |
| `teampulse-dlq-streak-processor`, `-challenge-processor`, `-analytics-aggregator` | An event with an invalid envelope: `aws events put-events --entries '[{"EventBusName":"teampulse","Source":"teampulse.tracking","DetailType":"ActivityLogged","Detail":"{}"}]'`. Each consumer dead-letters it |
| `teampulse-dlq-notification` | `aws sqs send-message --queue-url <NotificationQueueUrl> --message-body '{}'`. The worker moves an invalid message to `notification-dlq` at once |
| `teampulse-lambda-errors` | In the Lambda console, remove `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME` from `analytics-aggregator`'s environment, then log a day in the app. The function fails on the event. Restore the setting with `npm run deploy -w @teampulse/aws` |
| `teampulse-service-restarts` | A task whose container exits: `aws ecs run-task --cluster teampulse --task-definition teampulse-identity --launch-type FARGATE --network-configuration "$(aws ecs describe-services --cluster teampulse --services identity --query 'services[0].networkConfiguration' --output json)" --overrides '{"containerOverrides":[{"name":"identity","environment":[{"name":"Auth__PublicKeyPem","value":"invalid"}]}]}'`. Startup validation rejects the key and the container exits with code 1. (A `command` override doesn't work: the image's `ENTRYPOINT` is `dotnet <service>.dll`, so the command only becomes arguments the service ignores.) A rolling deployment doesn't count, because only the stop codes `EssentialContainerExited` and `TaskFailedToStart` do |

Remove what the dead-letter alarms left behind with `aws sqs purge-queue --queue-url <dead-letter queue URL>`.

### Reading the notification entries

Notifications are delivered as structured log entries in `/teampulse/notifications`. No TeamPulse
role can read that log group. Operators read it with their own IAM principals in the account (the
console, or `aws logs filter-log-events --log-group-name /teampulse/notifications --filter-pattern '{ $.userId = "<id>" }'`).
TeamPulse has no product role for this, so no application user can read the entries.

## Tear down

```sh
npm run destroy -w @teampulse/aws
```

It runs `cdk destroy --all --force` and deletes the log groups that the CDK's provider functions
leave behind (`/aws/lambda/TeamPulse-*`). Then it runs the leftovers report. It exits 0 only when
nothing is left.

Everything is deleted: the database (no final snapshot), the tables, the secrets, the images and the
bucket. A new deployment starts from empty, with a new administrator password.

To list what TeamPulse may have left in the region, without deleting anything:

```sh
npm run leftovers -w @teampulse/aws
```

It lists resources tagged `project=teampulse`, plus every load balancer, NAT gateway, public IPv4
address, RDS instance, `teampulse/*` repository, `teampulse-*` bucket and `/teampulse/*` or
`/aws/lambda/TeamPulse-*` log group in the region. RDS snapshots count only when they are
TeamPulse's (tagged `project=teampulse` or taken from a `teampulse-*` instance), so another
project's snapshots in the same account don't make it fail.

## Cost

Approximate prices (system design section 9.3, which quotes us-east-1; ap-south-1 is within a few
percent):

| Resource | Approx. cost |
|---|---|
| ALB | ~$0.0225/h + LCUs |
| 6 Fargate tasks (0.25 vCPU / 0.5 GB, ARM64) | ~$0.06/h |
| Public IPv4: 2 for the ALB + 1 per task | $0.005/h each, ~$0.04/h for 8 |
| RDS `db.t4g.micro` | ~$0.016/h |
| DynamoDB on demand, Lambda, SQS, EventBridge at demo volumes | under $0.01/day |
| **Total running 24/7, assignment deployment** | **~$3.3–3.8/day** |
| Production variant instead | About +$0.5/day |

On the credit-based Free Plan, this comes out of the credits. On the legacy 12-month free tier, it
is billed. Destroy after use.

## Design notes

### The production variant

`-c egress=nat-gateway` makes the application subnets private, with one NAT Gateway in the first
public subnet. Tasks then get no public address. The security groups are identical in both
variants, so tasks accept traffic only from the ALB either way. The deployed variant (`public`, the
default) saves the NAT Gateway's cost. It is not deployed for the assignment. CI synthesizes it and
the tests compare both variants.

### The edge

`-c edge` chooses what the browser talks to (system design D3 and D36):

- **`alb` (the default, deployed for the assignment).** The ALB is the edge, over HTTP. Its five
  API rules forward `/api/<service>/*`, and a catch-all rule sends every other path to
  `site-proxy`, one nginx Fargate task (`infra/aws/site-proxy/`). The proxy reads the static build
  from the private S3 bucket through the S3 gateway endpoint, answers app routes with `200.html`,
  and adds the security headers. The bucket admits unsigned reads only from that endpoint, so it
  keeps Block Public Access on. `AppUrl` is `http://<LoadBalancerDnsName>`. `cdk deploy` builds
  the proxy's image into the CDK's asset repository, so Docker must be running, as for the
  services' images.
- **`cloudfront` (the production target).** CloudFront serves the bucket and forwards `/api/*` to
  the ALB, over HTTPS with CloudFront's certificate. `AppUrl` is `https://<id>.cloudfront.net`.
  A new account may first need AWS to verify it (one-time preparation step 4).

Switching edges is a redeploy with the other value. The Registry, Data, Eventing and Monitoring
stacks don't change.

**Plain HTTP is a demonstration trade-off.** With the `alb` edge, passwords and tokens cross the
internet unencrypted. Use generated accounts only, and destroy the deployment after the
demonstration. The constitution allows this for the assignment deployment only (v1.4.0).

### The CloudFront-to-ALB hop

With `-c edge=cloudfront`, viewers reach CloudFront over HTTPS. CloudFront reaches the ALB over
HTTP, because the deployment has no domain of its own and so no certificate the ALB could present.
The hop is protected in two ways:
- The ALB's security group admits only CloudFront's address ranges.
- Every listener rule requires the secret `X-Origin-Verify` header that CloudFront adds. Anything
  else gets 403.

In production, the answer is a domain with an ACM certificate on an HTTPS listener, with CloudFront
using HTTPS to the origin.

### One deployment per account and region

Names such as the bus `teampulse`, the cluster, the tables, the queues and the log groups are fixed.
Code and the local stack share them. So only one deployment fits in an account and region. Use
another region or account for a second one.

### Where each service's AWS setup lives

Each microservice's AWS setup is in its own folder,
[`infra/aws/src/services/<service>/`](../../infra/aws/src/services), one file per AWS piece:
- `dependencies.ts`: exactly the shared resources it receives;
- `container.ts`: its environment and secrets;
- `permissions.ts`: its roles;
- `routing.ts`: its ALB rule;
- `scaling.ts`;
- `<service>-service.ts`, which composes them.

A service's Lambda lives in its folder too:
- `tracking/streak-processor.ts`;
- `challenge/challenge-processor.ts`;
- `insight/analytics-aggregator.ts`.

The shared infrastructure is in `src/platform/<area>/`, and the service-agnostic constructs are in
`src/building-blocks/`. The stacks in `src/stacks/` only compose them.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `imageTag is required` | A `cdk` command run by hand without `-c imageTag=<tag>`. Use `npm run deploy`, or pass the tag of the images in the repositories |
| `frontendBuildPath … must hold the app's static build` | Run `npm run build` first, or use `npm run deploy`, which builds it |
| `TeamPulse-Services` fails at `DatabaseBootstrap` | The bootstrap task couldn't create the databases. Its output is in the log group `/teampulse/db-bootstrap`. CloudFormation's events for the stack show the task's stop reason |
| A service never becomes healthy, and the deployment rolls back | The circuit breaker rolled it back. Read the service's log group `/teampulse/services/<service>` and the stopped task's reason in the ECS console |
| `CreateDistribution` refused on a new account | See [One-time preparation](#one-time-preparation), step 4 |
| `ECS Service Linked Role is not ready` at `AWS::ECS::Cluster` | The account's first ECS use. Wait a minute, delete the rolled-back `TeamPulse-Services` stack and deploy again (step 3 of [One-time preparation](#one-time-preparation) avoids it) |
| `nodejs26.x` not available in the region | Deploy with `-- -c lambdaRuntime=nodejs24.x` |

**Two Identity tasks starting at once.** Each service applies its migrations at startup. Identity
also creates the initial administrator. Both are safe when two tasks start together. To check this
on a fresh deployment, start two at once:

```sh
aws ecs run-task --cluster teampulse --task-definition teampulse-identity --count 2 --launch-type FARGATE \
  --network-configuration "$(aws ecs describe-services --cluster teampulse --services identity \
    --query 'services[0].networkConfiguration' --output json)"
```

Both should become healthy. `/teampulse/services/identity` should show one applied migration set and
one administrator created. Stop the two tasks afterwards with `aws ecs stop-task`.
