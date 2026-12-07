# Deployment screenshots

Console screenshots of one TeamPulse deployment, taken before it is destroyed. Save each as the file
named below, in this folder. Before committing, blur the account ID, any ARN that contains it and
the app's address (the ALB's DNS name).

The screenshots are presented, with each component's key settings, in
[cloud-deployment.md](../cloud-deployment.md). Files with a letter suffix (`03b`, `10b`, …) add a
second view of the same component. The deployment uses the default edge, the ALB with the site
proxy (system design D36). `03`, `06` to `09` and `22` were taken from that deployment on 2026-12-07;
the others come from the first deployment of the same stacks, on 2026-12-06, so their IDs differ.

| File | Console page | What it must show |
|---|---|---|
| `01-vpc-subnets.png` | VPC → Subnets, filtered on `TeamPulse-Network` | the six subnets (`public`, `app`, `data` in two AZs), their ranges `10.0.0.0/24` to `10.0.5.0/24`, and "Auto-assign public IPv4" off on `app` and `data` |
| `02-route-tables.png` | VPC → Route tables | six route tables, one per subnet: `0.0.0.0/0` to the Internet Gateway for `public` and `app`, only `local` for `data`, and the S3 and DynamoDB prefix-list routes on `app` |
| `03-security-groups.png` | VPC → Security groups | `alb-sg` (80 from `0.0.0.0/0`, the ALB being the edge), `svc-sg` (8080 from `alb-sg` and itself), `db-sg` (5432 from `svc-sg`) with their rules |
| `04-network-acls.png` | VPC → Network ACLs | `nacl-app` and `nacl-data`, their inbound and outbound entries and associated subnets |
| `05-gateway-endpoints.png` | VPC → Endpoints | the S3 and DynamoDB gateway endpoints and their route tables |
| `06-alb-rules.png` | EC2 → Load balancers → listener HTTP:80 → Rules | the five API rules (path and priority 10–50, no header condition), the `site-proxy` catch-all `/*` at priority 1000, and the default fixed 403 |
| `07-target-groups.png` | EC2 → Target groups, filtered on `TeamPu` | the six target groups (five services and `site-proxy`), IP targets on port 8080, all on the TeamPulse ALB |
| `07a-target-health-identity.png`, `07b-target-health-site-proxy.png` | EC2 → Target groups → a group → Targets | one healthy target each |
| `08-site-proxy.png` | S3 → the `teampulse-frontend-site…` bucket → Permissions | Block Public Access all on, and the bucket policy's `s3:GetObject` allowed only with `aws:SourceVpce` set to the S3 gateway endpoint |
| `09-ecs-services.png` | ECS → cluster `teampulse` → Services | the six services and `site-proxy` running 1/1, launch type Fargate, ARM64 |
| `10-ecs-scaling.png` | ECS → a service → Service auto scaling | minimum 1, maximum 2, the CPU and request-count policies |
| `11-ecr.png` | ECR → Private repositories | the six `teampulse/*` repositories, tag immutability, scan on push, and one image's scan results |
| `12-rds.png` | RDS → the instance → Configuration and Connectivity | PostgreSQL 18.6, `db.t4g.micro`, encrypted, not publicly accessible, the data subnets and `db-sg` |
| `13-dynamodb.png` | DynamoDB → Tables | the five tables, on-demand capacity |
| `14-eventbridge.png` | EventBridge → Buses → `teampulse` → Rules | the routing rules with their targets, and on the default bus `reminder-due-daily` and `teampulse-ecs-task-stops` |
| `15-lambdas.png` | Lambda → a consumer → Configuration | runtime, ARM64, 256 MB, 30 s, no VPC, asynchronous invocation (2 retries, 6 h, dead-letter queue) |
| `16-queues.png` | SQS → Queues | `notification`, `notification-dlq` and the three consumers' dead-letter queues |
| `17-secrets.png` | Secrets Manager → Secrets | the secret names only. Never open a value |
| `18-iam-roles.png` | IAM → Roles, filtered on `TeamPulse` | one execution and one task role per service, and a role per Lambda, each with its own policy |
| `19-log-groups.png` | CloudWatch → Log groups, filtered on `/teampulse` | the service, notification, bootstrap and task-stop log groups with 7-day retention |
| `20-dashboard.png` | CloudWatch → Dashboards → `TeamPulse` | the alarm row and the ECS and Lambda graphs |
| `21-alarms.png` | CloudWatch → Alarms | the ten `teampulse-*` alarms in OK |
| `22-app.png` | The app at the `AppUrl` output | the dashboard of a signed-in member, at `http://<LoadBalancerDnsName>` |
