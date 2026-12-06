# TeamPulse on AWS: deployed configuration

What runs in AWS, one component at a time, with a console screenshot of each. Region `ap-south-1`
(Mumbai). The account ID is masked in every screenshot.

- How to deploy: [aws.md](aws.md)
- Network diagram: [aws-architecture.drawio](../architecture/aws-architecture.drawio)
- Seven CDK stacks: Registry, Network, Data, Eventing, Services, Frontend, Monitoring

## Request path

```
Browser ─HTTPS─> CloudFront ─┬─ /*      -> S3 (static SvelteKit build)
                             └─ /api/*  -> ALB (public subnets) -> ECS Fargate tasks (app subnets)
                                                                    ├─ RDS PostgreSQL (data subnets)
                                                                    ├─ DynamoDB (gateway endpoint)
                                                                    └─ EventBridge -> Lambda / SQS
```

## Network

### Subnets

![Subnets](screenshots/01-vpc-subnets.png)

- VPC `10.0.0.0/16`, two AZs (`ap-south-1a`, `ap-south-1b`).
- Three tiers, a `/24` each per AZ: `public` (ALB), `app` (ECS tasks), `data` (RDS).
- `app` and `data` don't auto-assign public IPs.

### Route tables

![Route tables: the app subnet's routes](screenshots/02-route-tables.png)

- `public` and `app`: `0.0.0.0/0` to the Internet Gateway (assignment variant, no NAT cost, D13).
- `data`: `local` only. No route out.
- `app`: prefix-list routes to the S3 and DynamoDB gateway endpoints.

### Security groups

![alb-sg inbound](screenshots/03-security-groups.png)
![svc-sg inbound](screenshots/03b-security-group-svc.png)
![db-sg inbound](screenshots/03c-security-group-db.png)

| Group | Inbound |
|---|---|
| `alb-sg` | 80 from the CloudFront origin-facing prefix list only |
| `svc-sg` | 8080 from `alb-sg` and from itself |
| `db-sg` | 5432 from `svc-sg` only |

### Network ACLs

![nacl-app inbound](screenshots/04-network-acls.png)
![nacl-data inbound](screenshots/04b-network-acl-data.png)

- `nacl-app`: 8080 only from the VPC's public and app ranges (`10.0.0.0/22`), denied from anywhere
  else; return traffic on 1024–65535.
- `nacl-data`: 5432 only from the app ranges (`10.0.2.0/23`), replies only back to them.

### Gateway endpoints

![Gateway endpoints](screenshots/05-gateway-endpoints.png)

- S3 and DynamoDB gateway endpoints: free, and DynamoDB traffic stays in AWS.

## Load balancer

### Listener rules

![ALB rules](screenshots/06-alb-rules.png)

- One HTTP:80 listener; five path rules (`/api/identity/*` … `/api/insights/*`), priorities 10–50.
- Each rule also requires the secret `X-Origin-Verify` header that CloudFront adds (value hidden
  in the screenshot).
- Default action: fixed `403`.

### Target groups

![Target groups](screenshots/07-target-groups.png)
![Target health](screenshots/07a-target-health-identity.png)

- One target group per public service, health check `GET /health`.

## Compute (ECS Fargate)

### Services

![ECS services](screenshots/09-ecs-services.png)

- Cluster `teampulse`, six services, 1 task each, Fargate on ARM64, 0.25 vCPU / 512 MB.
- Deployment circuit breaker with rollback.
- Images `teampulse/<service>:<commit>`; config by environment variables, secrets by ARN.

### Auto scaling

![ECS scaling](screenshots/10-ecs-scaling.png)
![ECS service configuration](screenshots/10b-ecs-service-config.png)

- 1–2 tasks per service.
- Target tracking: CPU 70%, and 600 requests per target per minute for the five ALB services.
- Public IP on (assignment variant), 120 s health-check grace period for startup migrations.

### Container registry

![ECR](screenshots/11-ecr.png)

- Six `teampulse/*` repositories, tags immutable, scan on push.

## Data

### RDS PostgreSQL

![RDS configuration](screenshots/12-rds.png)
![RDS connectivity](screenshots/12b-rds-connectivity.png)

- PostgreSQL 18.6, `db.t4g.micro`, 20 GB, encrypted, single AZ.
- Not publicly accessible; data subnets; `db-sg`.
- One database and login per service, created by the `db-bootstrap` task (D31).

### DynamoDB

![DynamoDB tables](screenshots/13-dynamodb.png)

- Five tables, on-demand: `tracking-streaks`, `challenge-progress`, `insight-user-daily`,
  `insight-team-daily`, `notification-reminders`.

## Events

### EventBridge

![EventBridge rules](screenshots/14-eventbridge.png)

- Custom bus `teampulse`, 16 routing rules to three Lambdas and the `notification` queue.
- Default bus: `reminder-due-daily` (`cron(0 17 * * ? *)`) and `teampulse-ecs-task-stops`.

### Lambda consumers

![Lambda configuration](screenshots/15-lambdas.png)
![Lambda asynchronous invocation](screenshots/15b-lambda-async.png)

- `streak-processor`, `challenge-processor`, `analytics-aggregator`.
- `nodejs26.x`, arm64, 256 MB, 30 s, outside the VPC (D14).
- Async: 2 retries, 6 h maximum age, then the function's dead-letter queue.

### SQS

![Queues](screenshots/16-queues.png)

- `notification` (worker queue) with `notification-dlq` after 5 receives.
- One dead-letter queue per Lambda consumer.

## Security

### Secrets Manager

![Secrets](screenshots/17-secrets.png)

- Eight secrets: four database logins, the master login, the admin password, the token signing
  key, the `X-Origin-Verify` value.
- Generated in the account at deploy time; never in code, images or templates.

### IAM roles

![IAM roles](screenshots/18-iam-roles.png)

- One execution role and one task role per service, one role per Lambda.
- Explicit statements only, matched against data-model section 8. Identity's task role is empty.

## Monitoring

### Log groups

![Log groups](screenshots/19-log-groups.png)

- `/teampulse/services/<service>`, `/teampulse/notifications`, `/teampulse/db-bootstrap`,
  `/teampulse/ecs/task-stops`; 7-day retention.

### Dashboard

![Dashboard](screenshots/20-dashboard.png)

- Alarm row, ECS CPU and memory per service, Lambda invocations and durations.

### Alarms

![Alarms](screenshots/21-alarms.png)

| Alarm | Fires on |
|---|---|
| `alb-latency-p95` | p95 response time > 2 s, 3 of 5 minutes |
| `api-5xx` | ≥ 5 target 5xx in 5 minutes |
| `auth-failures` | ≥ 20 failed sign-ins in 5 minutes |
| `notification-queue-depth` | ≥ 100 waiting messages for 10 minutes |
| `dlq-*` (×4) | any message in a dead-letter queue |
| `lambda-errors` | any Lambda error in 5 minutes |
| `service-restarts` | a task stopped by a crash or failed start |

## Edge and the running app

CloudFront (`08-cloudfront.png`) and the app (`22-app.png`) are added once AWS verifies the account
for CloudFront.
