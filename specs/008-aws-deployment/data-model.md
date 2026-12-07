# Data Model: AWS Deployment

**Feature**: `008-aws-deployment` | **Date**: 2026-12-05 | **Plan**: [plan.md](plan.md)

This slice adds no application data. Its "entities" are the deployment's settings, resources,
configuration and permissions. They are written down here once, so the CDK app, its tests, the
deployment guide and the cloud check can all refer to the same table. Values come from system design
section 9.2 and the decisions in [research.md](research.md).

## 1. Deployment settings (CDK context)

| Key | Values | Default | Used by | Validation |
|---|---|---|---|---|
| `egress` | `public`, `nat-gateway` | `public` | Network, Services | Any other value stops synthesis: `egress must be "public" or "nat-gateway"` (FR-006) |
| `imageTag` | an image tag present in every repository | none | Services | Required for `Services`. The deployment script checks each repository holds it before deploying |
| `schedule:<name>` | a daily `cron(<minute> <hour> * * ? *)` expression | the entry's expression in `schedules.json` | Eventing | Must name an entry and match the same pattern as `schedules.schema.json` |
| `frontendBuildPath` | a folder | `frontend/web/build` | Frontend | Relative to the repository root. Must contain `200.html`. Tests point it at a fixture |
| `lambdaRuntime` | `nodejs26.x`, `nodejs24.x` | `nodejs26.x` | Eventing | Any other value stops synthesis: `lambdaRuntime must be "nodejs26.x" or "nodejs24.x"`. `nodejs24.x` is the recorded fallback for a region without `nodejs26.x` (spec edge case "The Lambda runtime", research R1) |

The account and region come from the deployer's credentials (`AWS_PROFILE`, `AWS_REGION`). Stacks are
environment-agnostic (research R2).

## 2. Stacks

| Stack | Outputs (exported only where another stack reads them) | Depends on |
|---|---|---|
| `TeamPulse-Registry` | `RepositoryUri<Service>` ×6 | – |
| `TeamPulse-Network` | VPC, subnet groups, `alb-sg`, `svc-sg`, `db-sg` | – |
| `TeamPulse-Data` | `DatabaseEndpoint`, the secrets' ARNs, `AdminPasswordSecretArn`, the public signing key, table names and ARNs | Network |
| `TeamPulse-Eventing` | bus ARN, queue URLs and ARNs, function names | Data |
| `TeamPulse-Services` | `LoadBalancerDnsName`, `ClusterName`, target group and service names | Registry, Network, Data, Eventing |
| `TeamPulse-Frontend` | `AppUrl` (`http://<LoadBalancerDnsName>` with the ALB as the edge, `https://<id>.cloudfront.net` behind CloudFront), `Edge`, `BucketName`, and `DistributionId` behind CloudFront (system design D36) | Network, Data, Services |
| `TeamPulse-Monitoring` | `DashboardUrl` | Services, Eventing |

`AppUrl`, `AdminPasswordSecretArn`, `LoadBalancerDnsName`, `ClusterName` and `DashboardUrl` are
what the scripts and the guide read ([contracts/deployer-interface.md](contracts/deployer-interface.md)).

## 3. Names and tags

- **Tag on every taggable resource:** `project=teampulse`.
- **Fixed names** (one deployment per account and region):

  | Kind | Names |
  |---|---|
  | ECR repositories | `teampulse/identity`, `teampulse/habit`, `teampulse/tracking`, `teampulse/challenge`, `teampulse/insight`, `teampulse/notification` |
  | ECS | cluster `teampulse`; services `identity`, `habit`, `tracking`, `challenge`, `insight`, `notification`; Service Connect namespace `teampulse.local` |
  | EventBridge | bus `teampulse`; rules as in `routing.json`; scheduled rules as in `schedules.json`; `teampulse-ecs-task-stops` on the default bus |
  | Lambda | `streak-processor`, `challenge-processor`, `analytics-aggregator` |
  | SQS | `notification`, `notification-dlq`, `streak-processor-dlq`, `challenge-processor-dlq`, `analytics-aggregator-dlq` |
  | DynamoDB | `tracking-streaks`, `challenge-progress`, `insight-user-daily`, `insight-team-daily`, `notification-reminders` |
  | Log groups | `/teampulse/services/<service>`, `/aws/lambda/<function>`, `/teampulse/notifications`, `/teampulse/ecs/task-stops` |
  | CloudWatch | dashboard `TeamPulse`; alarms `teampulse-<kind>[-<target>]` (section 10) |

- **Generated names:** secrets, IAM roles, the bucket, the ALB, target groups, the RDS instance and
  its subnet and parameter groups.

## 4. Network

### 4.1 Subnets and route tables

| Group | AZ a | AZ b | Route tables | Default route (assignment / production) | NACL (assignment / production) |
|---|---|---|---|---|---|
| `public` | `10.0.0.0/24` | `10.0.1.0/24` | `rt-public-a`, `rt-public-b` | IGW / IGW | default / default |
| `app` | `10.0.2.0/24` | `10.0.3.0/24` | `rt-app-a`, `rt-app-b` | IGW / NAT Gateway (in `public` a) | `nacl-app` / default |
| `data` | `10.0.4.0/24` | `10.0.5.0/24` | `rt-data-a`, `rt-data-b` | none / none | `nacl-data` / `nacl-data` |

Gateway endpoints S3 and DynamoDB: routes in `rt-app-a` and `rt-app-b` only.

### 4.2 Security groups

| Group | Inbound | Outbound |
|---|---|---|
| `alb-sg` | TCP 80 from the CloudFront origin-facing prefix list | TCP 8080 to `svc-sg` |
| `svc-sg` | TCP 8080 from `alb-sg`; TCP 8080 from `svc-sg` | all |
| `db-sg` | TCP 5432 from `svc-sg` | none |

### 4.3 Network ACL entries

| NACL | Direction | Rule | Action | Protocol and ports | Peer |
|---|---|---|---|---|---|
| `nacl-app` | in | 100 | allow | TCP 8080 | `10.0.0.0/22` |
| `nacl-app` | in | 110 | deny | TCP 8080 | `0.0.0.0/0` |
| `nacl-app` | in | 120 | allow | TCP 1024–65535 | `0.0.0.0/0` |
| `nacl-app` | out | 100 | allow | all | `0.0.0.0/0` |
| `nacl-data` | in | 100 | allow | TCP 5432 | `10.0.2.0/23` |
| `nacl-data` | out | 100 | allow | TCP 1024–65535 | `10.0.2.0/23` |

Every other packet falls to the NACL's implicit deny.

## 5. Secrets

| Secret | Content | Generated by | Injected as | Into |
|---|---|---|---|---|
| RDS master | JSON with `username` `teampulse_admin`, `password` | RDS | `PGUSER`, `PGPASSWORD` | `db-bootstrap` |
| `identity` database | `{"username":"identity_svc","password":…}` | Secrets Manager | `Database__Password` (field `password`); `IDENTITY_DB_PASSWORD` | Identity; `db-bootstrap` |
| `habit` database | as above, `habit_svc` | Secrets Manager | as above | Habit; `db-bootstrap` |
| `tracking` database | as above, `tracking_svc` | Secrets Manager | as above | Event Tracking; `db-bootstrap` |
| `challenge` database | as above, `challenge_svc` | Secrets Manager | as above | Challenge; `db-bootstrap` |
| Signing key | RSA 2048 private key, PKCS#8 PEM | `SigningKeyPair` | `Auth__PrivateKeyPem` | Identity |
| Initial administrator | 32 alphanumeric characters | Secrets Manager | `InitialAdmin__Password` | Identity |
| Origin header | 32 alphanumeric characters | Secrets Manager | dynamic reference | CloudFront origin header, ALB rule conditions |

Each value is generated once, at creation, and survives every redeploy (FR-034).

## 6. Service deployments

All six: image `<account>.dkr.ecr.<region>.amazonaws.com/teampulse/<service>:<imageTag>`, ARM64,
0.25 vCPU and 0.5 GB, port 8080, `/health`, log group `/teampulse/services/<service>`, desired 1,
scaling 1–2.

| Service | Path prefixes (ALB rule) | Rule priority | Service Connect | Scaling signals |
|---|---|---|---|---|
| Identity | `/api/identity/*` | 10 | – | CPU, requests |
| Habit | `/api/habits`, `/api/habits/*` | 20 | server `habit:8080` | CPU, requests |
| Event Tracking | `/api/tracking/*` | 30 | client | CPU, requests |
| Challenge | `/api/challenges`, `/api/challenges/*` | 40 | – | CPU, requests |
| Insight | `/api/insights/*` | 50 | – | CPU, requests |
| Notification | none (no target group) | – | – | CPU |

The prefixes don't overlap, so the priorities only need to be distinct. Each service's
`routing.ts` takes its priority from this table.

### 6.1 Environment (non-secret configuration)

The same names as `compose.yaml`; only the values differ. Local-only settings (`*__ServiceUrl`,
`Database__SslMode=Disable`, `OTEL_EXPORTER_OTLP_ENDPOINT`, `*__TimeoutMs`) are left out, so the AWS
defaults apply.

| Setting | Identity | Habit | Tracking | Challenge | Insight | Notification |
|---|---|---|---|---|---|---|
| `Logging__LogLevel__Default` = `Information` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `AWS_REGION` = the stack's region | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `Auth__Issuer` = `teampulse-identity`, `Auth__Audience` = `teampulse-api` | ✓ | ✓ | ✓ | ✓ | ✓ | – |
| `Auth__PublicKeyPem` = the public signing key | ✓ | ✓ | ✓ | ✓ | ✓ | – |
| `Database__Host` = the RDS endpoint, `Database__Name` = `<service>`, `Database__Username` = `<service>_svc` | ✓ | ✓ | ✓ | ✓ | – | – |
| `Events__BusName` = `teampulse` | – | ✓ | ✓ | ✓ | – | – |
| `HabitApi__BaseUrl` = `http://habit:8080` | – | – | ✓ | – | – | – |
| `Streaks__TableName` = `tracking-streaks` | – | – | ✓ | – | – | – |
| `Progress__TableName` = `challenge-progress` | – | – | – | ✓ | – | – |
| `UserDaily__TableName`, `TeamDaily__TableName` | – | – | – | – | ✓ | – |
| `Queue__Url`, `Queue__DeadLetterUrl` = the queue URLs | – | – | – | – | – | ✓ |
| `Reminders__TableName` = `notification-reminders` | – | – | – | – | – | ✓ |
| `NotificationLog__Target` = `cloudwatch`, `NotificationLog__LogGroupName` = `/teampulse/notifications` | – | – | – | – | – | ✓ |

Table names are set explicitly even where they equal the code's default, so the task definition
documents them. Implementation tasks confirm each setting's name against the options classes.

### 6.2 Secrets

As section 5: Identity gets `Database__Password`, `Auth__PrivateKeyPem` and
`InitialAdmin__Password`; Habit, Event Tracking and Challenge get `Database__Password`; Insight and
Notification get none.

## 7. Consumer deployments

| Function | Rules targeting it | Table grants | Publishes | Environment |
|---|---|---|---|---|
| `streak-processor` | `activity-logged-to-streak-processor` | `tracking-streaks` read/write | yes | `EVENT_BUS_NAME`, `STREAK_PROCESSOR_TABLE_NAME`, `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL` |
| `challenge-processor` | 4 rules (`*-to-challenge-processor`) | `challenge-progress` read/write | yes | `EVENT_BUS_NAME`, `CHALLENGE_PROCESSOR_TABLE_NAME`, `CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL` |
| `analytics-aggregator` | 3 rules (`*-to-analytics-aggregator`) | `insight-user-daily`, `insight-team-daily` read/write | no | `EVENT_BUS_NAME`, `ANALYTICS_AGGREGATOR_TABLE_NAME`, `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME`, `ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL` |

Each function also gets `NODE_OPTIONS=--enable-source-maps`. All: `nodejs26.x`, ARM64, 256 MB, 30 s,
async invoke 2 retries and 6 hours, dead-letter queue `<function>-dlq`, outside the VPC.

## 8. Roles and permissions

| Role | Allowed actions | On |
|---|---|---|
| `<service>` execution (×6) | `ecr:BatchGetImage`, `ecr:GetDownloadUrlForLayer`, `ecr:BatchCheckLayerAvailability`; `ecr:GetAuthorizationToken`; `logs:CreateLogStream`, `logs:PutLogEvents`; `secretsmanager:GetSecretValue`, `secretsmanager:DescribeSecret` | its repository; `*` (no resource-level permissions); its log group; its secrets (section 6.2) |
| Identity task | none | – |
| Habit task | `events:PutEvents` | bus `teampulse` |
| Tracking task | `events:PutEvents`; `dynamodb:GetItem`, `dynamodb:Query` | bus; `tracking-streaks` |
| Challenge task | `events:PutEvents`; `dynamodb:GetItem`, `dynamodb:Query` | bus; `challenge-progress` |
| Insight task | `dynamodb:GetItem`, `dynamodb:Query` | `insight-user-daily`, `insight-team-daily` |
| Notification task | `sqs:ReceiveMessage`, `sqs:DeleteMessage`, `sqs:ChangeMessageVisibility`; `sqs:SendMessage`; `dynamodb:GetItem`, `dynamodb:PutItem`, `dynamodb:UpdateItem`, `dynamodb:DeleteItem`, `dynamodb:Query`; `logs:CreateLogStream`, `logs:PutLogEvents` | `notification`; `notification-dlq`; `notification-reminders`; `/teampulse/notifications` |
| `<function>` (×3) | `logs:CreateLogStream`, `logs:PutLogEvents`; `dynamodb:GetItem`, `dynamodb:PutItem`, `dynamodb:UpdateItem`, `dynamodb:DeleteItem`, `dynamodb:Query`, `dynamodb:ConditionCheckItem`; `sqs:SendMessage`; `events:PutEvents` (only `streak-processor` and `challenge-processor`) | its log group; its tables (section 7); its dead-letter queue; bus |
| `db-bootstrap` execution | as a service execution role, with the public image needing no ECR pull | its log group; the master and four database secrets |
| `db-bootstrap` task | none | – |
| `SigningKeyPair` handler | `secretsmanager:GetSecretValue`, `secretsmanager:PutSecretValue` | the signing-key secret |
| Bootstrap runner handlers | `ecs:RunTask`; `ecs:DescribeTasks`; `iam:PassRole` | the bootstrap task definition; tasks in cluster `teampulse`; the bootstrap execution and task roles |
| Prefix-list lookup | `ec2:DescribeManagedPrefixLists` | `*` (no resource-level permissions) |

The CDK's own handlers (`BucketDeployment`, `autoDeleteObjects`, `Provider` framework, log retention)
keep the permissions the CDK gives them, scoped to their resources. The wildcard exceptions are
listed in a test (research R11).

## 9. Queues and tables

- **Queues**, SSE-SQS encryption:
  - `notification`: visibility 60 s, receive wait 20 s, retention 4 days, redrive to
    `notification-dlq` after 5 receives. Its queue policy admits `events.amazonaws.com` for the
    eight `*-to-notification` rules and the scheduled rules, by source ARN.
  - `notification-dlq`, `streak-processor-dlq`, `challenge-processor-dlq` and
    `analytics-aggregator-dlq`: retention 14 days.
- **Tables:** exactly `infra/local/dynamodb/tables.json`. Keys `pk` and `sk` (strings), on demand,
  TTL attribute `expiresAt`.

## 10. Alarms

| Alarm | Metric | Statistic, period | Threshold |
|---|---|---|---|
| `teampulse-alb-latency-p95` | `AWS/ApplicationELB` `TargetResponseTime` (the ALB) | p95, 1 min | > 2 s for 3 of 5 periods |
| `teampulse-api-5xx` | `AWS/ApplicationELB` `HTTPCode_Target_5XX_Count` | Sum, 5 min | ≥ 5 |
| `teampulse-auth-failures` | `TeamPulse` `AuthFailures` | Sum, 5 min | ≥ 20 |
| `teampulse-notification-queue-depth` | `AWS/SQS` `ApproximateNumberOfMessagesVisible` (`notification`) | Max, 5 min | ≥ 100 for 2 periods |
| `teampulse-dlq-streak-processor` | `AWS/SQS` `ApproximateNumberOfMessagesVisible` (`streak-processor-dlq`) | Max, 1 min | ≥ 1 |
| `teampulse-dlq-challenge-processor` | the same for `challenge-processor-dlq` | Max, 1 min | ≥ 1 |
| `teampulse-dlq-analytics-aggregator` | the same for `analytics-aggregator-dlq` | Max, 1 min | ≥ 1 |
| `teampulse-dlq-notification` | the same for `notification-dlq` | Max, 1 min | ≥ 1 |
| `teampulse-lambda-errors` | `AWS/Lambda` `Errors` (account-wide) | Sum, 5 min | ≥ 1 |
| `teampulse-service-restarts` | `TeamPulse` `ServiceRestarts` | Sum, 5 min | ≥ 1 |

All alarms treat missing data as `notBreaching`, so an idle deployment stays green. Ten alarm
metrics, the free tier's limit.

## 11. Custom resources

| Resource | Stack | Create | Update | Delete |
|---|---|---|---|---|
| `CloudFrontPrefixList` (`AwsCustomResource`) | Network | look up the prefix list ID | look up again | nothing |
| `SigningKeyPair` | Data | generate, store the private key, return the public key | derive the public key from the stored key | nothing |
| `DatabaseBootstrap` (`Provider`) | Services | run `db-bootstrap`, wait for exit 0 | the same, when the script hash or a secret ARN changes | nothing |

## 12. Teardown

Every resource has `RemovalPolicy.DESTROY`. Additionally:
- the repositories are emptied (`emptyOnDelete`);
- the bucket is emptied (`autoDeleteObjects`);
- RDS takes no final snapshot and deletes its automated backups;
- secrets go into their recovery window (not billed);
- `destroy` deletes the provider functions' implicit `/aws/lambda/TeamPulse-*` log groups;
- `leftovers` lists anything remaining (research R13).

## 13. Service dependencies (FR-053, research R18)

Each service folder's `dependencies.ts` declares exactly these; the stacks fill them and nothing
else reaches the service. All types are CDK interfaces (`ITable`, `ISecret` and so on).

**Shared parts:**
- **`ServiceRuntime`**, given to all six: the cluster, the app subnets, `svc-sg`, the
  public-address flag (from `egress`), the image tag, and the service's own repository.
- **`PublicApiRoute`**, given to the five public services: the ALB listener and the origin header
  secret.

| Service | Its own dependencies beyond the shared parts |
|---|---|
| Identity | `PublicApiRoute`; database endpoint; `identity` database secret; signing key secret; initial administrator secret; public signing key |
| Habit | `PublicApiRoute`; database endpoint; `habit` database secret; public signing key; bus `teampulse`; Service Connect namespace |
| Event Tracking | `PublicApiRoute`; database endpoint; `tracking` database secret; public signing key; bus; table `tracking-streaks`; Service Connect namespace |
| Challenge | `PublicApiRoute`; database endpoint; `challenge` database secret; public signing key; bus; table `challenge-progress` |
| Insight | `PublicApiRoute`; public signing key; tables `insight-user-daily`, `insight-team-daily` |
| Notification | queue `notification`; queue `notification-dlq`; table `notification-reminders` (it creates its own log group `/teampulse/notifications`) |

| Lambda (in its service's folder) | Dependencies |
|---|---|
| `streak-processor` (tracking) | bus; table `tracking-streaks` (it creates its own dead-letter queue and log group) |
| `challenge-processor` (challenge) | bus; table `challenge-progress` |
| `analytics-aggregator` (insight) | tables `insight-user-daily`, `insight-team-daily`; the bus's name only, for `EVENT_BUS_NAME`, which the shared consumer module requires of every function (`backend/lambdas/shared/src/config.ts`). It gets no `events:PutEvents` grant, because it publishes nothing |

Every service class exposes the same `TeamPulseService` shape to the monitoring stack: its ECS
service, its log group, and its target group when it has one.
