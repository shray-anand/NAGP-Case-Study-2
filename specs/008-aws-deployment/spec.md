# Feature Specification: AWS Deployment

**Feature Branch**: `008-aws-deployment`

**Created**: 2026-12-05

**Status**: Draft

**Input**: User description: "Slice 9: AWS deployment. Provision the TeamPulse AWS target architecture
with the CDK app in infra/aws/, as described in docs/architecture/system-design.md (AWS mapping,
section 9; slice order, section 11; decisions D13, D14 and related)."

Slices 2 to 8 built the whole product, and it runs locally under Docker Compose with stand-ins for
every AWS-managed piece (system design section 9.1). The case study, however, is graded on a **cloud
deployment**: the submission asks for cloud deployment screenshots and a demo recording that walks
through "all the important components with their critical configurations in the AWS console" and
shows the running application. This slice puts the same system into an AWS account, reproducibly, and
takes it away again.

The system design already fixes:
- **What runs where** (section 9.2): CloudFront in front of a private S3 bucket and the ALB; a VPC
  with public, app and data tiers over two Availability Zones; ECS Fargate services with Service
  Connect; one RDS PostgreSQL instance with a database per service; DynamoDB tables; the custom
  EventBridge bus `teampulse`; three Lambda consumers outside the VPC (D9, D14); the notification SQS
  queue and the dead-letter queues; Secrets Manager; CloudWatch.
- **The two network variants** (D13): the assignment deployment (app tier routed to the Internet
  Gateway, a public IPv4 address per task, the default and the one actually deployed) and the
  production target (private app tier behind a NAT Gateway), switched by one value.
- **The subnet plan, security groups, network ACLs and gateway endpoints** (section 9.2 tables).
- **HTTPS through CloudFront's default certificate**, no custom domain, and an ALB that accepts only
  CloudFront's address ranges carrying a secret origin header (D3).
- **Least-privilege roles**: one execution role and one task role per service, one role per Lambda,
  with the permissions listed in section 9.2.
- **The alarms and the dashboard** (section 6) and the notification log group `/teampulse/notifications`
  (D27).
- **Routing and schedules come from the shared files** `contracts/events/routing.json` and
  `contracts/events/schedules.json`, read by both the local dispatcher and the cloud definition
  (section 4.3, D28).
- **Infrastructure as code** with AWS CDK in TypeScript, split into network, data, eventing, services
  and frontend stacks (D6, constitution), in `infra/aws/` (section 10).
- **Cost policy** (section 9.3): deploy for testing and the demo, then destroy.

This spec doesn't reopen any of them. It states what the deployment must achieve and how that is
verified.

**Actors:**
- **Deployer:** the project owner, with credentials for one AWS account. Deploys, verifies, records
  the demo and destroys the deployment.
- **Member, manager, administrator:** the product's users, now using the cloud deployment through its
  public address exactly as they use the local stack.
- **Operator:** whoever watches the running deployment through its logs, dashboard and alarms.
- **Evaluator:** a grader who reads the repository, the deployment guide and the screenshots, and
  watches the demo recording. They never need an AWS account.

## Clarifications

### Session 2026-12-05

- Q: How should each microservice's cloud setup be split into code? → A: Each microservice gets its own folder of AWS setup, with each AWS piece it uses in its own file (container and configuration, permissions, load balancer route, scaling, and its Lambda where it owns one). The shared infrastructure is split the same way, one AWS service per file (network, data, events, edge, monitoring).
- Q: How should the CDK code explain itself to someone reading it? → A: A concise doc comment on every file, exported class, function and setting, saying what it sets up and why, with the requirement or decision it implements (for example FR-011, D13); short inline comments only on non-obvious AWS settings. Comments stay brief: one or two lines, no restating the code.
- Q: What should each service's setup code receive from the shared infrastructure? → A: Only the specific resources it uses, through a small typed list of dependencies per service (for example Event Tracking: the bus, `tracking-streaks`, its database secret); never whole shared stacks. Each service's setup can be built and tested on its own.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Deploy the whole system and use it over HTTPS (Priority: P1)

The deployer starts from an AWS account that has never held TeamPulse. Following the deployment guide,
they build the images, run the deployment, and receive one public HTTPS address. They open it, sign in
as the initial administrator (whose password they read from the account's secret store), create a
team, register a member, create a habit, mark it done for today and open the analytics page. Every
page behaves as it does locally.

**Why this priority**: Without a working deployment there are no screenshots and no demo recording,
two of the graded deliverables. Every other story builds on it.

**Independent Test**: In an account with no TeamPulse resources, follow the guide from the top, then
complete the user walkthrough (register → create a habit → mark it done or missed → mark the habit
completed → view analytics) in a browser at the public address.

**Acceptance Scenarios**:

1. **Given** an AWS account with no TeamPulse resources and a deployer with the tools the guide lists,
   **When** they follow the guide, **Then** the deployment completes without manual steps in the AWS
   console and prints the public HTTPS address.
2. **Given** a completed deployment, **When** a visitor opens the public address, **Then** the app
   loads over HTTPS with a valid certificate, and a deep link such as `/habits/team`, opened directly
   or refreshed, shows that page rather than an error.
3. **Given** a completed deployment, **When** the deployer reads the initial administrator's password
   from the secret store and signs in, **Then** the administrator pages work, and the administrator can
   create teams, users and challenges.
4. **Given** a registered member, **When** they create a habit, log a day, view their history and
   streak, join a challenge and open their analytics, **Then** each operation succeeds through the
   public address with the same behaviour as under Docker Compose.
5. **Given** the deployment, **When** the deployer inspects the running services, **Then** each of the
   six services runs from the same image that the local stack builds, configured only through
   environment variables and the secret store (constitution Principle V).

---

### User Story 2 - The event pipeline works in the cloud (Priority: P1)

A member marks a habit as done. Within seconds their streak updates, their challenge progress and
their team's standing move, their own analytics count the day, and, once a third teammate has
contributed, the team's figures appear. At the daily reminder time, members with an active habit not
yet logged that day get a reminder in the notification log group. An event that a consumer can never
process ends up in that consumer's dead-letter queue.

**Why this priority**: The case study's backbone is "RDS → EventBridge → Lambda → DynamoDB →
Notification" (end-to-end flow, steps 2 to 6). A deployment where only the request path works shows
half of the architecture.

**Independent Test**: With three members of one team enrolled in one challenge, have each log a day,
then read the streak, the challenge leaderboard, own analytics and the team analytics through the
public address, and find the matching notification entries in the notification log group. Trigger a
reminder run and find the reminders.

**Acceptance Scenarios**:

1. **Given** a member with an active habit, **When** they mark today done, **Then** their streak reads
   1 or more through the public address within 10 seconds.
2. **Given** three members of one team enrolled in a challenge on that activity type, **When** each
   logs a done day, **Then** the challenge leaderboard shows the team's score, each member sees their
   own progress and `first-step` badge, and the team's analytics bucket for that day is shown, all
   within 10 seconds of the third log.
3. **Given** a streak reaching 3 days, a badge awarded or a challenge joined, **When** the worker
   processes the event, **Then** exactly one matching entry appears in the notification log group,
   keyed by the member's opaque identifier, holding only categorical content, and no such entry
   appears in any service's operational log group.
4. **Given** the daily reminder schedule, **When** it fires (or the deployer starts a reminder run for
   a chosen day as the guide describes), **Then** each member with an active habit not logged that day
   gets exactly one reminder entry.
5. **Given** an event that fails a consumer's envelope check is put on the bus, **When** the consumer
   receives it, **Then** it lands in that consumer's dead-letter queue and the "dead-letter queue not
   empty" alarm goes into the alarm state.
6. **Given** the routing rules and schedules in the shared contract files, **When** the deployment is
   defined, **Then** every rule and schedule in those files exists in the cloud, with the same matching
   and targets, and none exists that the files don't describe.

---

### User Story 3 - Only the front door is reachable, and privacy holds in the cloud (Priority: P2)

A security reviewer checks the deployment against the case study's security requirements. The only
public entry points are the HTTPS address and, behind it, the load balancer, which refuses requests
that don't come through the CDN. Services refuse traffic from anywhere but the load balancer and each
other, even though each task has a public address in the assignment deployment. The database has no
route to or from the internet. Each service and each consumer can touch only its own data, and no
secret appears in the repository, the images or the configuration. A manager is still refused an
individual's records.

**Why this priority**: Security groups, NACLs, least-privilege IAM and Secrets Manager are named in
the case study and are what the demo recording must show in the console. It is P2 only because it
needs Story 1 deployed first.

**Independent Test**: From outside AWS, probe the load balancer's own address without the origin
header and a task's public address on its service port; inspect every role's permissions and the
route tables; scan the repository and the images for secrets; call an individual endpoint with a
manager's token through the public address.

**Acceptance Scenarios**:

1. **Given** the deployment, **When** someone calls the load balancer's own address directly (without
   going through the CDN), **Then** the request is refused or times out.
2. **Given** the assignment variant, **When** someone outside the VPC connects to a task's public
   address on any port, **Then** the connection is refused or times out.
3. **Given** the database, **When** its network placement is inspected, **Then** it sits in the data
   subnets, its route tables have no internet route, and it accepts connections only from the services'
   security group, over TLS.
4. **Given** each service's and each consumer's role, **When** its permissions are reviewed, **Then**
   they match the section 9.2 table exactly: no wildcard actions, resources limited to that service's
   own tables, queues, secrets, log groups and the bus, and a service with no AWS needs (Identity) has
   no permissions.
5. **Given** each service's secrets (database credentials, Identity's token signing key, the initial
   administrator's password, the origin header value), **When** the deployment is inspected, **Then**
   they live only in the account's secret store, each readable only by the service that needs it, and
   none appears in the repository, in an image, in a template output or in plain environment
   variables.
6. **Given** a manager's token, **When** they request a member's individual habits, entries, streaks
   or analytics through the public address, **Then** every request is refused, as it is locally
   (constitution Principle I).

---

### User Story 4 - Operators see health, failures and alarms in one place (Priority: P3)

An operator opens one dashboard and sees request latency, API failures, authentication failures,
notification queue depth, dead-letter queues, consumer errors and service restarts. Each has an alarm.
They follow one request from the browser through a service and the bus into a consumer, using the
correlation ID in the logs.

**Why this priority**: The case study requires "CloudWatch dashboards and alarms for latency, API
failures, auth failures, queue depth and service restarts", and the recording must show them. It
follows the working deployment.

**Independent Test**: Open the dashboard after the walkthrough; provoke each alarm's condition (failed
sign-ins, a stopped task, a dead-lettered event, a backed-up queue) and watch the alarm change state;
search the logs for one correlation ID.

**Acceptance Scenarios**:

1. **Given** the deployment, **When** the operator opens the dashboard, **Then** it shows a widget for
   every alarm in section 6 of the system design.
2. **Given** each alarm in section 6, **When** its condition is provoked, **Then** the alarm enters the
   alarm state within 10 minutes, and returns to OK once the condition clears.
3. **Given** a request that logs an activity, **When** the operator searches the logs for its
   correlation ID, **Then** they find entries from the service, from each consumer the event reached
   and from the notification worker, and none of the entries contains a habit name, note, password or
   token.
4. **Given** the log groups, **When** their settings are inspected, **Then** operational logs are kept
   for 7 days, and the notification entries are in their own log group, separate from every
   operational log group.

---

### User Story 5 - Tear it down and bring it back (Priority: P3)

After the demo, the deployer destroys the deployment, and the account stops costing money. Later they
deploy again from the same commit, and get a working system again, with a fresh administrator
password and a new empty data set.

**Why this priority**: Cost control is the stated reason for infrastructure as code (D6, section 9.3).
A teardown that leaves an RDS instance, an ALB or public addresses running defeats it.

**Independent Test**: Destroy, then list the account's billable resources tagged for TeamPulse (and
the untagged kinds that can leak: load balancers, public addresses, NAT gateways, database instances,
log groups, image repositories, buckets) in the region; then deploy again and repeat the walkthrough.

**Acceptance Scenarios**:

1. **Given** a running deployment, **When** the deployer runs the documented teardown, **Then** it
   finishes without manual console steps, and no TeamPulse resource that bills by the hour or by
   storage remains, including image repositories with images in them, non-empty buckets, log groups
   and database snapshots.
2. **Given** a torn-down account, **When** the deployer deploys again from the same commit, **Then**
   the deployment succeeds and the walkthrough works.
3. **Given** a running deployment, **When** the deployer deploys again after a code change, **Then**
   only the changed parts are replaced, the secrets and data are kept, and a service whose new version
   fails its health check rolls back to the previous version on its own.

---

### User Story 6 - The production network variant from the same definition (Priority: P4)

A reviewer asks how this would run in production. The deployer switches the one network setting to
the production target and shows the resulting definition: the app tier is private, egress goes
through a NAT Gateway, tasks have no public addresses, and everything else, security groups included,
is identical.

**Why this priority**: D13 promises this variant, and the network diagram already draws it, but the
assignment deploys only the cheaper one. Showing that the definition produces it is enough.

**Independent Test**: Produce both variants' definitions without deploying, and compare them.

**Acceptance Scenarios**:

1. **Given** the network setting left at its default, **When** the definition is produced, **Then** it
   is the assignment variant of section 9.2.
2. **Given** the production setting, **When** the definition is produced, **Then** it differs from the
   assignment variant only in the app tier's default route (a NAT Gateway in one public subnet), the
   tasks' public addresses (none) and the app tier's NACL (the default), as the section 9.2 comparison
   table lists.
3. **Given** an unknown value for the setting, **When** the definition is produced, **Then** it fails
   with a message naming the allowed values.

---

### User Story 7 - An evaluator understands the cloud deployment without an AWS account (Priority: P3)

An evaluator reads the README and the deployment guide, compares the network diagram with the
screenshots, and watches the demo recording. They can tell which AWS service does what, how the
deployment maps to the local stack, what it costs and how to reproduce it.

**Why this priority**: The network diagram, the cloud deployment screenshots and the demo recording
are graded deliverables. The deployment must be documented so they can be produced and understood.

**Independent Test**: A reader with no AWS access follows the documentation and can answer: what is
public, where each service's data lives, how an event travels, which alarms exist, how to deploy and
how to destroy.

**Acceptance Scenarios**:

1. **Given** the repository, **When** an evaluator reads the README, **Then** it has a cloud
   deployment section that links the deployment guide, the network diagram and the screenshots, and
   states the cost and the deploy-then-destroy policy.
2. **Given** the deployment guide, **When** the deployer follows it, **Then** it covers prerequisites,
   first-time account preparation, building and publishing the images, deploying, reading the
   administrator password, verifying, triggering a reminder run, and tearing down.
3. **Given** the guide's screenshot checklist, **When** the deployer captures it, **Then** the
   screenshots cover the network (VPC, subnets, route tables, security groups, NACLs), the load
   balancer and CDN, the container services and their scaling, the image repositories, the database,
   the DynamoDB tables, the bus and its rules, the Lambdas, the queues, the secret store, the roles,
   the logs, the dashboard and the alarms, plus the running app.
4. **Given** the network diagram, **When** it is compared with the deployed account, **Then** every
   subnet, route, gateway, security group and endpoint it draws exists as drawn.

---

### Edge Cases

- **First deployment before any image exists:** the container services cannot start without images.
  The guide's order (and the definition) must ensure images are published before services need them,
  and a deployment with a missing image must fail clearly rather than hang.
- **A fresh database server:** the per-service databases and their users, which the local init script
  creates, must also exist in the cloud before the services start, each with its own credentials and
  no access to another service's database.
- **Migrations against the cloud database:** the services apply migrations at startup, as locally; this
  must work over the enforced TLS connection.
- **Two tasks of one service starting at once** (auto scaling): migrations, seeders and the initial
  administrator must not fail or duplicate when two copies start together.
- **A new task's first requests:** the services' warm-up reads and connection setup must not make the
  load balancer mark a healthy task as failing.
- **Deep links and refreshes:** every app route served from the bucket must fall back to the app's
  fallback page; `/api/*` paths must never be cached.
- **A redeploy of the frontend:** a visitor must get the new app, not a stale cached copy of the entry
  page.
- **The Lambda runtime:** if the chosen Node.js runtime isn't available in the region, the fallback
  runtime recorded in the stack choices is used.
- **Throttling and cost:** the tables are billed on demand (D33), so a walkthrough burst isn't
  throttled, and their cost at demo volumes stays under a cent a day. If a store call still fails,
  the consumers retry and then dead-letter, so no event is lost silently.
- **Account limits:** a new account may have low limits (for example on concurrent Fargate tasks or on
  public addresses); the guide must say which limits the deployment needs.
- **Teardown with data in place:** non-empty buckets, image repositories with images, log groups and
  the database (no final snapshot) must not block or survive the teardown.
- **A secret changed between deployments:** a redeploy must not silently rotate the token signing key,
  the database passwords or the origin header value, because that would sign out every user or break
  connections.
- **Time zone:** the reminder schedule fires in UTC in the cloud, as locally.
- **A run of the deployment against an account that already has a different TeamPulse deployment in
  the region:** the guide must state that one deployment per account and region is supported.

## Requirements *(mandatory)*

### Functional Requirements

**Deployment lifecycle**

- **FR-001**: The deployment MUST be defined entirely as code in `infra/aws/`, using the stack split
  of D6 and D30 (registry, network, data, eventing, services, frontend, monitoring), and MUST deploy into an AWS account with no
  manual console steps beyond the one-time account preparation the guide lists.
- **FR-002**: The deployer MUST be able to build and publish every service image, the frontend and the
  Lambda packages, deploy, and tear down with documented commands. The guide MUST give the commands in
  order.
- **FR-003**: The deployment MUST publish one public HTTPS address (the CDN address) as its output.
- **FR-004**: The documented teardown MUST remove every resource the deployment created, including
  image repositories with images, buckets with objects, log groups and the database without a final
  snapshot. Data loss on teardown is accepted (section 9.3).
- **FR-005**: A redeploy of an unchanged commit MUST change nothing. A redeploy after a change MUST keep
  the secrets and the data, and MUST roll a service back on its own when its new version fails its
  health checks.
- **FR-006**: The deployment MUST select its network variant from one setting (D13), defaulting to the
  assignment variant, and MUST reject an unknown value.
- **FR-007**: Every resource the deployment creates MUST carry a common project tag, so that the
  deployer can list what is left after a teardown.

**Network** (section 9.2)

- **FR-008**: The network MUST follow the section 9.2 subnet plan: two Availability Zones, one public,
  one app and one data subnet per zone, the listed ranges, and the listed route tables per variant.
- **FR-009**: The data subnets MUST have no route to or from the internet in either variant.
- **FR-010**: The S3 and DynamoDB gateway endpoints MUST be routed from the app subnets only. No
  interface endpoint is created.
- **FR-011**: The security groups MUST match the section 9.2 table: the load balancer accepts only its
  listener port from the CDN's origin-facing address list; tasks accept only their service port from
  the load balancer and from each other; the database accepts only its port from the tasks.
- **FR-012**: The network ACLs MUST match section 9.2: the data subnets admit only the database port
  from the app subnets plus return traffic, and in the assignment variant the app subnets admit the
  service port only from the public and app subnets, with an explicit deny before the rule that admits
  return traffic.
- **FR-013**: In the production variant the app tier MUST reach the internet only through one NAT
  Gateway and tasks MUST get no public address; everything else MUST be identical to the assignment
  variant.

**Edge and frontend** (section 4.1, D3)

- **FR-014**: The CDN MUST serve the app's static build from a private bucket that only the CDN can
  read, and MUST rewrite app routes to the fallback page `200.html`.
- **FR-015**: The CDN MUST forward `/api/<service>/*` to the load balancer with caching disabled,
  passing the `Authorization` header and the query string, and adding the secret origin header.
- **FR-016**: The load balancer MUST route each service's path prefix to that service's target group,
  MUST refuse requests without the correct origin header, and MUST health-check each target on its
  `/health` endpoint.
- **FR-017**: After a frontend deployment, visitors MUST receive the new entry page without waiting for
  a cache to expire.

**Compute and images** (section 9.2)

- **FR-018**: Each of the six services MUST run as its own container service, from its own image
  repository, with one task desired and auto scaling to at most two on CPU and on requests per target.
  The Notification worker has no load balancer target and scales on CPU only.
- **FR-019**: The images MUST be the ones the Compose stack builds from the same Dockerfiles; the
  services MUST differ between local and cloud only in configuration (Principle V).
- **FR-020**: Each image repository MUST scan images on push and keep only the last 3 images.
- **FR-021**: Event Tracking MUST reach Habit by the same service name it uses locally, through the
  cloud's service discovery (D2).
- **FR-022**: Each service's non-secret configuration (service URLs, the token validation key, table,
  queue, bus and log group names, the notification sink, the region) MUST be injected as environment
  variables.

**Data** (sections 3 and 9.2)

- **FR-023**: One PostgreSQL instance MUST host one database per service that owns one (Identity,
  Habit, Event Tracking, Challenge), each with its own user and credentials, none able to reach another
  service's database. It MUST be single-AZ, encrypted at rest, of the small instance class section 9.2
  names, and MUST enforce TLS.
- **FR-024**: The per-service databases and users MUST be created by the deployment, before the
  services first start, without a manual step.
- **FR-025**: The DynamoDB tables MUST match the local table definitions in
  `infra/local/dynamodb/tables.json` (names, keys, indexes, billing mode, time-to-live attributes):
  `tracking-streaks`, `challenge-progress`, `insight-user-daily`, `insight-team-daily` and
  `notification-reminders`, billed on demand (D33), so bursts aren't throttled and a demo day costs
  under a cent.

**Eventing** (section 4.3, D22, D28)

- **FR-026**: The custom bus `teampulse` MUST carry every rule in `contracts/events/routing.json`, with
  the same source and detail-type matching and the same targets, read from that file and not copied.
- **FR-027**: Each Lambda target MUST be invoked asynchronously with 2 retries and a 6-hour maximum
  event age, and MUST have its own dead-letter queue, `<function>-dlq` (D22).
- **FR-028**: The notification queue MUST move a message to `notification-dlq` after 5 receives.
- **FR-029**: Every schedule in `contracts/events/schedules.json` MUST become a scheduled rule on the
  default bus that writes the scheduled message straight to its queue in the routed-event shape (D28).
- **FR-030**: The three Lambdas (`streak-processor`, `challenge-processor`, `analytics-aggregator`)
  MUST run outside the VPC (D9, D14), from the same code that the local dispatcher hosts, with their
  per-function settings as environment variables.
- **FR-031**: The Habit, Event Tracking and Challenge outboxes, and the Lambdas, MUST publish to the
  bus with the same code that publishes to the local dispatcher, with only the endpoint configuration
  changed.

**Secrets and identity** (section 5, Principle VI)

- **FR-032**: The secret store MUST hold each service's database credentials, Identity's token signing
  key, the initial administrator's password and the origin header value, generated in the account at
  first deployment. No secret value may appear in the repository, an image, a template, a deployment
  output or a plain environment variable.
- **FR-033**: Each service MUST be able to read only its own secrets; the token validation (public) key
  MUST reach the other services as non-secret configuration.
- **FR-034**: Secrets MUST stay the same across redeploys and change only when the deployment is
  destroyed and created again.
- **FR-035**: The guide MUST tell the deployer how to read the initial administrator's password from
  the secret store.

**Access control** (section 9.2)

- **FR-036**: Each service MUST have its own execution role (pull its images, write its logs, read its
  own secrets) and its own task role with exactly the permissions of the section 9.2 table.
- **FR-037**: Each Lambda MUST have its own role covering only its own tables, putting events on the
  bus when it publishes (`streak-processor` and `challenge-processor`), sending to its own dead-letter queue and writing its logs.
- **FR-038**: The permissions MUST be scoped to named resources wherever the AWS service supports it;
  any exception MUST be listed in the plan with its reason.

**Observability** (sections 6 and 9.2, D27)

- **FR-039**: Every service and Lambda MUST send its structured stdout logs to its own log group with
  7-day retention.
- **FR-040**: The notification worker MUST write notification entries to the `/teampulse/notifications`
  log group (D27), which no service or Lambda role can read.
- **FR-041**: The deployment MUST create the alarms of section 6 (ALB p95 latency, API failures,
  authentication failures, notification queue depth, dead-letter queue not empty (one alarm per
  dead-letter queue), Lambda errors, service restarts), staying within the free tier's 10 alarms, and
  one dashboard showing all of them.
- **FR-042**: Logs in the cloud MUST carry the correlation ID and trace ID, so one request can be
  followed across services, the bus and the consumers.

**Verification**

- **FR-043**: The cloud definition MUST have automated tests that run without AWS credentials and
  check, at least: both network variants against the section 9.2 tables, the security group and NACL
  rules, that every routing rule and schedule in the contract files is present and nothing else, that
  every role's permissions match section 9.2, that no secret value is in the produced templates, and
  that the table definitions match `infra/local/dynamodb/tables.json`.
- **FR-044**: Continuous integration MUST build, test and produce the cloud definition on every push,
  without AWS credentials and without deploying.
- **FR-045**: A cloud verification check MUST be runnable from the deployer's machine against the
  public address. It MUST cover, at least, sign-in, the walkthrough's steps, the arrival of the
  streak, challenge progress and analytics after a log, the manager refusal from Story 3, and the
  rejection of a direct call to the load balancer.

**Code organization** (clarified 2026-12-05; numbered after the documentation group, which keeps
its earlier numbers)

- **FR-050**: The cloud definition MUST give each of the six microservices its own folder, holding
  one file per AWS piece the service uses: its container and configuration, its permissions, its
  load balancer route (for the five public services), its scaling, and its Lambda where the service
  owns one (Event Tracking, Challenge, Insight). A file for one service MUST NOT define another
  service's resources.
- **FR-051**: The shared infrastructure MUST be split the same way, one AWS service per file, grouped
  by area: network (VPC, security groups, network ACLs, endpoints), data (database, tables, secrets),
  events (bus, rules, schedules, queues), edge (load balancer, CDN, bucket) and monitoring (metric
  filters, alarms, dashboard). Each log group is created with the service, Lambda or task that
  writes to it.
- **FR-052**: Every file, exported class, function and setting in the cloud definition MUST carry a
  concise doc comment (one or two lines) saying what it sets up and why, citing the requirement or
  decision it implements (for example FR-011, D13). Non-obvious AWS settings MUST carry a short
  inline comment. Comments MUST NOT restate what the code already says.
- **FR-053**: Each microservice's and Lambda's setup MUST declare a small, typed list of the shared
  resources it uses (for example the bus, its own tables, its own secrets) and receive only those,
  never whole shared stacks, so that it can't reach or grant itself access to another service's
  resources. Each service's setup MUST be buildable on its own in a test with stand-in resources.

**Documentation** (submission deliverables)

- **FR-046**: The repository MUST contain a deployment guide covering Story 7's scenario 2, the
  account limits and one-time preparation the deployment needs, the cost estimate of section 9.3, and
  a screenshot checklist covering Story 7's scenario 3.
- **FR-047**: The README MUST gain a cloud deployment section that maps each local stand-in to its AWS
  service (section 9.1) and links the guide, the network diagram and the screenshots.
- **FR-048**: The network diagram (`docs/architecture/aws-architecture.drawio`) and section 9.2 MUST
  match what is deployed; any difference found while building this slice MUST be fixed in the design
  document first (its decision log, when a decision changes).
- **FR-049**: CLAUDE.md MUST list the new commands and the versions chosen for the cloud definition.

### Key Entities

- **Deployment:** one instance of TeamPulse in one AWS account and region, made of the five stacks, with
  a network variant and a project tag. Created, updated and destroyed as a whole.
- **Network variant:** the setting that decides the app tier's egress (Internet Gateway or NAT
  Gateway) and whether tasks get public addresses (D13).
- **Service deployment:** one of the six services in the cloud: its image repository, container
  service, task and execution roles, secrets, log group, scaling and, except Notification, its load
  balancer target and path prefix.
- **Consumer deployment:** one Lambda: its code package, role, settings, dead-letter queue, log group
  and the routing rules that target it.
- **Secret:** a generated value kept in the account's secret store and readable by one service: a
  database credential, the token signing key, the initial administrator's password, the origin header
  value.
- **Routing rule and schedule:** entries of the shared contract files, each turned into a cloud rule.
- **Alarm:** one of the section 6 alarms, its metric, threshold and dashboard widget.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: Starting from an account with no TeamPulse resources, a deployer following only the
  guide has a working public address in under 60 minutes, of which their own hands-on steps take under
  15 minutes.
- **SC-002**: The full user walkthrough (register, create a habit, mark it done or missed, mark the
  habit completed, view analytics) completes at the public address with no error, every time it is
  repeated after a fresh deployment.
- **SC-003**: After a member logs a day, their streak, own challenge progress and own analytics show
  the change within 10 seconds in 95% of attempts; a matching notification entry appears within 30
  seconds.
- **SC-004**: Page loads and API calls during the walkthrough complete within 2 seconds at the 95th
  percentile, measured from the deployer's browser.
- **SC-005**: 0 of the probes from Story 3 (direct load balancer calls, connections to task public
  addresses, connections to the database from outside) succeed.
- **SC-006**: 0 secret values are found by a secret scan of the repository, the published images and
  the produced templates.
- **SC-007**: Each of the 10 alarms (7 kinds) changes state within 10 minutes of its condition being
  provoked.
- **SC-008**: After the documented teardown, 0 billable TeamPulse resources remain in the account, as
  listed by project tag and by resource kind.
- **SC-009**: Running the assignment variant 24 hours costs no more than $4 (section 9.3 estimate), so a
  deploy, demo and destroy cycle of one day stays under $5.
- **SC-010**: Two consecutive deploy-and-destroy cycles from the same commit both succeed with no change
  to the code or the guide.
- **SC-011**: The cloud definition's automated tests, run without AWS credentials, pass in continuous
  integration on every push.

## Assumptions

- **One account, one region, one deployment.** The deployer uses one AWS account they control, in
  `ap-south-1` (the deployer's nearest region; section 9.3 prices `us-east-1`, within a few percent)
  unless they choose another in the setting the guide names. Only one TeamPulse deployment per account and region is supported.
- **Deployment from the deployer's machine.** Images are built and published, and the definition
  deployed, from the deployer's own machine with Docker, Node.js and AWS credentials. Continuous
  integration only builds, tests and produces the definition; it never holds AWS credentials or
  deploys. A deployment pipeline is out of scope.
- **The account is prepared once** for CDK deployments (bootstrapping) and has the default limits of a
  new account; the guide lists what that preparation involves.
- **No custom domain.** HTTPS comes from the CDN's default certificate, and the CDN-to-load-balancer hop
  is HTTP with the origin header (D3).
- **Fresh data per deployment.** A deployment starts with no users except the generated initial
  administrator, no teams and no habits. There are no backups and no data migration between
  deployments; destroying loses the data (section 9.3).
- **No local-only tooling in the cloud.** The dispatcher's `/_local/*` endpoints, the trace viewer,
  Grafana and Loki are not deployed (D8). Where the local smoke checks seed the bus or read Loki, the
  cloud verification check uses the public API and the log service instead, or leaves the step to the
  local checks.
- **A reminder run on demand** is started by the deployer sending the scheduled message for a chosen
  day to the notification queue, as the guide describes, since the local `/_local/schedules` endpoint
  doesn't exist in the cloud.
- **The application code is complete.** This slice adds configuration and, where the cloud needs it, the
  smallest code changes to read it (for example the notification sink and the AWS endpoints, already
  switched by configuration in slices 4 to 8). It adds no product features.
- **The demo recording and the screenshots** are captured by the deployer from a running deployment;
  this slice provides the guide and the checklist, not the recording itself.
- **Costs** follow section 9.3. The deployer destroys the deployment after testing and after the demo.
