# Contract: Deployer Interface

The commands a deployer runs, all from the repository root, through the `@teampulse/aws` workspace
(`infra/aws/`). Every command uses the AWS credentials and region of the current shell
(`AWS_PROFILE`, `AWS_REGION`). None of them prints a secret value.

## Prerequisites the commands check

Each command that talks to AWS first checks, and exits with code 2 and one line naming the missing
piece:
- `aws sts get-caller-identity` succeeds, and a region is set;
- for `deploy`: `docker buildx` is available, and the `CDKToolkit` bootstrap stack exists in the
  account and region (otherwise: "run `npx cdk bootstrap` once, see docs/deployment/aws.md").

## Commands

| Command | Does | Exit code |
|---|---|---|
| `npm run synth -w @teampulse/aws [-- -c egress=nat-gateway] [-- -c edge=cloudfront]` | `cdk synth --all -q -c imageTag=synth`: produces the templates without credentials | 0, or 1 on a synthesis or validation error |
| `npm run deploy -w @teampulse/aws [-- --allow-dirty] [-- -c egress=… -c edge=… -c schedule:<name>=… -c lambdaRuntime=…]` | Research R2 steps 1–5: checks; deploys `Registry`; builds and pushes the six `linux/arm64` images tagged with the commit (skipping tags already present); builds the frontend with `TEAMPULSE_VERSION=<tag>`, so an unchanged commit builds identical files; deploys every stack with `-c imageTag=<tag>`; prints `AppUrl`, `DashboardUrl` and the command that prints the administrator password | 0 when every stack is deployed; 1 otherwise, with the failing step named |
| `npm run destroy -w @teampulse/aws` | `cdk destroy --all --force`; deletes the provider functions' `/aws/lambda/TeamPulse-*` log groups; runs `leftovers` | 0 when `leftovers` finds nothing; 1 otherwise |
| `npm run leftovers -w @teampulse/aws` | Lists every resource tagged `project=teampulse`, and every load balancer, NAT gateway, public IPv4 address or RDS instance, every RDS snapshot tagged `project=teampulse` or taken from a `teampulse-*` instance, ECR repository `teampulse/*`, bucket `teampulse-*` and log group `/teampulse/*` or `/aws/lambda/TeamPulse-*` in the region. The `CDKToolkit` stack is reported on its own line as account preparation | 0 when nothing is listed (SC-008); 1 otherwise |
| `npm run verify -w @teampulse/aws` | Reads the stack outputs, the administrator password and the tasks' public addresses, then runs the `cloud` smoke check ([cloud-verification.md](cloud-verification.md)) | the `cloud` check's exit code |
| `npm run reminders -w @teampulse/aws -- --date YYYY-MM-DD [--schedule reminder-due-daily]` | Sends the scheduled rule's message for that date to the schedule's queue: the message the rule would have sent at the schedule's time on that day, with a new UUID as `id` | 0 when SQS accepts the message |

**Dirty working tree:** `deploy` refuses with exit code 2 unless `--allow-dirty` is given; then the
image tag is `<commit>-<yyyyMMddHHmmss>`, so no tag is ever reused for different content (the
repositories are tag-immutable).

## CDK context values

[data-model.md](../data-model.md) section 1: `egress`, `imageTag`, `schedule:<name>`,
`frontendBuildPath`, plus `edge` (`alb`, the default, or `cloudfront`; system design D36). Passed with `-c key=value` after `--`.

## Stack outputs relied on

| Output | Stack | Used by |
|---|---|---|
| `AppUrl` | `TeamPulse-Frontend` | the guide, `deploy`'s summary, `verify` (`GATEWAY_URL`) |
| `Edge` | `TeamPulse-Frontend` | `verify` (`CLOUD_EDGE`) |
| `AdminPasswordSecretArn` | `TeamPulse-Data` | the guide (`aws secretsmanager get-secret-value --secret-id <arn> --query SecretString --output text`), `verify` |
| `LoadBalancerDnsName` | `TeamPulse-Services` | `verify` (the direct-call probe) |
| `ClusterName` | `TeamPulse-Services` | `verify` (task addresses) |
| `NotificationQueueUrl` | `TeamPulse-Eventing` | `reminders` |
| `DatabaseEndpoint` | `TeamPulse-Data` | `verify` (the private-address check) |
| `DashboardUrl` | `TeamPulse-Monitoring` | the guide, `deploy`'s summary |

Output names are stable; renaming one is a breaking change to this contract and the guide.
