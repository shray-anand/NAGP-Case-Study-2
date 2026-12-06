# Quickstart: Validating the AWS Deployment

**Feature**: `008-aws-deployment` | **Plan**: [plan.md](plan.md)

How to prove the slice works. Part A needs no AWS account and is what CI runs. Part B needs an
account and costs money (about $3.5 a day while deployed, research R17), so it is done for testing
and the demo, then torn down. Commands are in
[contracts/deployer-interface.md](contracts/deployer-interface.md); the step-by-step deployment guide
for evaluators is `docs/deployment/aws.md`, written in this slice.

## Prerequisites

- Node 26.13.1 and `npm ci` at the repository root.
- Docker. For Part A, only for the bootstrap script test (`testcontainers`); on this machine set
  `DOCKER_HOST` as CLAUDE.md describes. For Part B, Docker with `buildx`.
- Part B only:
  - AWS CLI v2 with credentials for one account, and a region (`ap-south-1`, the deployed region, unless chosen otherwise).
  - The account prepared once with `npx cdk bootstrap` (from `infra/aws/`), with the limits that
    `docs/deployment/aws.md` lists.

## Part A: without AWS (every push)

| # | Run | Expect | Covers |
|---|---|---|---|
| A1 | `npm run build && npm run lint` | `tsc` passes for `@teampulse/aws` | – |
| A2 | `npm test -w @teampulse/aws` | every assertion test passes: each service and Lambda built alone (`test/services/`), the platform areas (`test/platform/`), the whole-app checks (IAM, secrets, tags, removal policies, routing parity, both variants), the doc-comment check, the bootstrap script against Postgres twice, the reminder message | FR-043, FR-050 to FR-053, SC-011 |
| A3 | `npm run synth -w @teampulse/aws` and `npm run synth -w @teampulse/aws -- -c egress=nat-gateway` | both succeed; the three Lambdas bundle | FR-006, FR-044, Story 6 #1–#2 |
| A4 | `npm run synth -w @teampulse/aws -- -c egress=private` | fails, naming `public` and `nat-gateway` | Story 6 #3 |
| A5 | `grep -rE "BEGIN (RSA )?PRIVATE KEY\|\"SecretString\"" infra/aws/cdk.out` | no match | FR-032, SC-006 |
| A6 | `docker compose up -d --wait --build` then `docker compose run --rm smoke all` | the local stack still passes after the Dockerfiles' `$BUILDPLATFORM` change | Principle V |

## Part B: in an AWS account

| # | Do | Expect | Covers |
|---|---|---|---|
| B1 | `npm run leftovers -w @teampulse/aws` on the empty account | exit 0, only `CDKToolkit` reported | precondition |
| B2 | `time npm run deploy -w @teampulse/aws` | exit 0 in under 60 minutes, printing `AppUrl` and `DashboardUrl`; the deployer's own work is that command plus reading the password | Story 1 #1, SC-001 |
| B3 | Open `AppUrl`; open `AppUrl/habits/team` directly and refresh | the app over HTTPS, valid certificate; the deep link shows the sign-in page, then the page after sign-in | Story 1 #2 |
| B4 | Read the administrator password (the guide's command); sign in; create a team, a member and a challenge | everything works | Story 1 #3 |
| B5 | As the member, follow the user walkthrough in the browser: register, create a habit, mark it done or missed, mark it completed, open Analytics | each step works; the streak and own analytics show the day within seconds | Story 1 #4, SC-002, SC-004 |
| B6 | `npm run verify -w @teampulse/aws` | every `cloud` step passes ([contracts/cloud-verification.md](contracts/cloud-verification.md)) | Stories 1–3, SC-002, SC-003, SC-005 |
| B7 | In the console: ECS task definitions and ECR | each service runs `teampulse/<service>:<commit>`, the same Dockerfile as Compose; configuration only through environment and secrets. A gitleaks scan of one pushed image's `/app` (as CI scans the Compose images) finds nothing | Story 1 #5, FR-019, SC-006 |
| B8 | `aws ecs run-task` twice at once with Identity's task definition, against the fresh deployment's database (the guide's troubleshooting section has the command) | both start healthy; the logs show one applied migration set and one initial administrator | edge case "two tasks starting at once" |
| B9 | Put an event with an invalid envelope on the bus: `aws events put-events` with source `teampulse.tracking`, detail-type `ActivityLogged`, detail `{}` | within 10 minutes it sits in each of the three consumers' dead-letter queues, and their `teampulse-dlq-*` alarms are in ALARM | Story 2 #5 |
| B10 | Provoke each of the other alarms with the guide's section "Provoking each alarm", one command each: 25 failed sign-ins (auth failures); a task whose container exits (restarts; a rolling deployment must not count); the worker scaled to 0 while 100 events arrive (queue depth); a Lambda given a missing setting (Lambda errors); Insight's task role temporarily without its table read, then repeated reads (5xx); a slow-response probe for latency | each alarm turns ALARM within 10 minutes and back to OK after the condition clears; the dashboard shows each | Story 4 #1–#2, SC-007 |
| B11 | Logs Insights, the saved query "Follow a correlation ID", with a correlation ID from a B5 request (`X-Correlation-ID` response header) | entries from Event Tracking, each consumer, and the worker; none holds a habit name, note, password or token | Story 4 #3, FR-042 |
| B12 | Log groups in the console | 7-day retention everywhere; notification entries only in `/teampulse/notifications` | Story 4 #4 |
| B13 | Review the roles in IAM against [data-model.md](data-model.md) section 8 | exact match; Identity's task role has no policy | Story 3 #4 |
| B14 | Review Secrets Manager and the task definitions | secrets only as ARNs in task definitions; nothing secret in environment variables or stack outputs | Story 3 #5 |
| B15 | First `npm run deploy` again with no change: `npx cdk diff` (from `infra/aws`, with the same `imageTag`) reports no differences and no stack updates. Then change one service (any visible log message), `npm run deploy` again | only that service's images and service change; secrets and data are kept. Then push an image whose container exits at start: the deployment rolls back on its own | Story 5 #3, FR-005 (all three parts) |
| B16 | Capture the screenshots on `docs/deployment/screenshots/README.md`'s checklist; record the demo | – | Story 7 |
| B17 | `npm run destroy -w @teampulse/aws` | exit 0; `leftovers` reports nothing but `CDKToolkit` | Story 5 #1, SC-008 |
| B18 | `npm run deploy` again from the same commit, then `npm run verify`, then `npm run destroy` | all succeed (two full cycles, SC-010); the administrator password differs from the first deployment's | Story 5 #2, SC-010 |
| B19 | Billing: the cost explorer for the day of the deployment | under $5 for a one-day deploy-demo-destroy cycle | SC-009 |

**Production variant (Story 6):** shown with A3's templates, the section 9.2 comparison table, and
the network diagram. It isn't deployed.
