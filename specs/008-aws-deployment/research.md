# Research: AWS Deployment

**Feature**: `008-aws-deployment` | **Date**: 2026-12-05 | **Plan**: [plan.md](plan.md)

Each item records a decision, why it was taken and what was rejected. Items marked **new decision**
add an entry to the system design's decision log (section 12) in this phase.

## R1. Versions and toolchain

- **Decision:**
  - `aws-cdk-lib` **2.278.0** (released 2026-11-20, npm `latest`) with `constructs` **10.8.1**, and
    the CDK CLI `aws-cdk` **2.1149.0**, run through `npx cdk` from the workspace. Since February 2025
    the CLI and the library are versioned separately, and any current CLI deploys any supported
    library version.
  - `esbuild` **0.28.2** as a development dependency of the CDK workspace, so `NodejsFunction`
    bundles the Lambdas locally without Docker (R10).
  - New AWS SDK clients for the deployment scripts and the cloud check, all on the repository's one
    SDK version **3.1169.0**: `client-cloudformation`, `client-secrets-manager`, `client-ecs`,
    `client-ec2`, `client-ecr`, `client-sqs`, `client-cloudwatch-logs`,
    `client-resource-groups-tagging-api`. The custom-resource handlers use the SDK that the Lambda
    runtime provides, so they bundle nothing.
  - **Lambda runtime `nodejs26.x`**, generally available since 2026-11-20 in every region with Lambda
    (it went through a public preview first; the identifier didn't change). If `aws-cdk-lib` 2.278.0
    has no `Runtime.NODEJS_26_X` constant, the stack uses
    `new Runtime('nodejs26.x', RuntimeFamily.NODEJS)`. `nodejs24.x` stays the recorded fallback, chosen with
    `-c lambdaRuntime=nodejs24.x` (data-model section 1) for a region that lacks 26.
  - **RDS PostgreSQL 18.6**, the same minor version as the local `postgres:18.6` image. RDS also
    offers 18.7; 18.6 keeps parity (Principle V). `autoMinorVersionUpgrade` is off, so a deployment
    doesn't change version under the demo.
  - **The CDK app is TypeScript run by Node's type stripping**, like the dispatcher and the Lambdas:
    `cdk.json` runs `node bin/teampulse.ts`. Only erasable syntax works, and imports use explicit
    `.ts` extensions. CDK classes are imported from submodule paths (`aws-cdk-lib/aws-ec2`), whose
    CommonJS re-exports Node's ESM loader detects; the root `aws-cdk-lib` path is used only for core
    classes (`App`, `Stack`, `Duration`). The first implementation task proves this with
    `cdk synth`; if named imports fail, the workspace switches to `"type": "commonjs"` with the same
    sources.
  - **Tests** use `node --test` with `aws-cdk-lib/assertions`, as every other Node workspace except
    the app.
- **Rationale:** the constitution requires CDK in TypeScript. Keeping one SDK version and one way of
  running TypeScript (no `ts-node`, no build step) matches slices 4 to 8.
- **Alternatives considered:** `ts-node` or `tsx` as the CDK app runner, which adds a TypeScript
  executor next to Node's own. `projen`, which brings opinions about the whole repository layout.
  Pinning the Lambdas to `nodejs24.x`, which isn't needed now that 26 is GA.

## R2. Stacks, deployment order and image publishing (new decision D30)

- **Decision:** seven stacks in one CDK app, `infra/aws/bin/teampulse.ts`, all prefixed
  `TeamPulse-`:

  | Stack | Holds | Depends on |
  |---|---|---|
  | `Registry` | the six ECR repositories | – |
  | `Network` | VPC, subnets, route tables, gateway endpoints, NACLs, the three security groups, the NAT Gateway (production variant) | – |
  | `Data` | RDS and its parameter group, the five DynamoDB tables, every generated secret, the signing key pair | Network |
  | `Eventing` | the `teampulse` bus, routing rules, scheduled rules, the three Lambdas and their dead-letter queues, the notification queue and its dead-letter queue | Data |
  | `Services` | the ECS cluster, the Service Connect namespace, the ALB, the database bootstrap, the six services, their roles, log groups and scaling | Registry, Network, Data, Eventing |
  | `Frontend` | the S3 bucket, the CloudFront distribution and function, the static build upload | Data, Services |
  | `Monitoring` | the metric filters, the task-stop rule, the alarms, the dashboard and a saved Logs Insights query | Services, Eventing |

  - **D6 named five stacks.** `Registry` is added because images must exist in their repositories
    before any service can start (spec edge case "first deployment before any image exists"), so the
    repositories deploy first, on their own. `Monitoring` is separated because it reads every other
    stack and changes on its own schedule. D6's entry is revised.
  - **Order of a deployment**, run by `npm run deploy -w @teampulse/aws` (contract
    [deployer-interface.md](contracts/deployer-interface.md)):
    1. Check the tools and the credentials, and refuse a dirty working tree unless `--allow-dirty`.
    2. `cdk deploy TeamPulse-Registry`.
    3. Build the six service images for `linux/arm64` (R3) and push any that the repository doesn't
       already hold, tagged with the 12-character commit hash (with `--allow-dirty`, the hash plus a
       UTC timestamp).
    4. Build the component library and the app (`npm run build -w @teampulse/ui-components -w
       @teampulse/web`), with `TEAMPULSE_VERSION=<tag>`. The app's `vite.config.ts` passes it to
       SvelteKit as `version.name`, whose default is the build time. With the default, every build
       differs, so every deployment would upload the frontend again and invalidate the CDN. With
       the tag, an unchanged commit builds identical files and the Frontend stack doesn't change
       (FR-005).
    5. `cdk deploy --all -c imageTag=<tag> --require-approval never`, then print the outputs.
  - **Teardown** is `npm run destroy -w @teampulse/aws`: `cdk destroy --all --force`, then removal
    of the Lambda log groups that the CDK's own provider functions leave behind, then the leftovers
    report (R14).
  - **Stacks are environment-agnostic.** No construct looks anything up at synthesis time, so CI
    synthesizes and tests the app without credentials (FR-044). The account and region come from the
    deployer's credentials at deploy time. The one value that differs per region, the CloudFront
    prefix list, is looked up at deploy time (R4).
- **Rationale:** a script that runs the steps in a fixed order is the smallest thing that makes the
  first deployment work from an empty account (SC-001) while keeping per-service repositories with
  their own lifecycle (FR-020).
- **Alternatives considered:**
  - **`DockerImageAsset` built by `cdk deploy`:** the images land in the CDK's shared bootstrap
    repository, which has no per-service scanning or lifecycle, and copying them on needs a
    third-party construct (`cdk-ecr-deployment`).
  - **ECR repositories inside `Services`:** the services would be created before their images exist,
    and the first deployment would fail on the deployment circuit breaker.
  - **A CI/CD pipeline (CDK Pipelines or GitHub OIDC):** out of scope by the spec's assumptions; it
    also puts long-lived deploy rights next to a public repository.
  - **Five stacks, with the alarms in `Services`:** works, but every alarm change would redeploy the
    services stack, and the dashboard would be lost in it in the console.

## R3. Image architecture: ARM64 (new decision D34)

- **Decision:** Fargate tasks and Lambdas run on **ARM64 (Graviton)**. The deployment script builds
  with `docker buildx build --platform linux/arm64 --provenance=false`.
  - **Dockerfile change:** each service Dockerfile's SDK stage becomes `FROM
    --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24 AS build`. Restore and
    publish then run natively on any build machine, and the output is portable anyway (a
    framework-dependent build with `UseAppHost=false` and no native dependencies). Only the final
    `aspnet` stage, which runs no `RUN` step, is pulled for the target platform. Under Compose
    `$BUILDPLATFORM` equals the target, so local builds don't change.
  - `--provenance=false` keeps one image manifest per tag, so ECR's "keep the last 3 images" rule
    counts images, not attestation manifests.
- **Rationale:** ARM64 Fargate is about 20% cheaper per vCPU-hour, and the deployer's machine is
  Apple silicon, so builds are native. A Windows or Linux x86 builder still works without emulation
  thanks to `$BUILDPLATFORM`. The Lambdas are plain bundled JavaScript (R10), so they don't care.
- **Alternatives considered:** x86_64 everywhere, which is more expensive and, on Apple silicon,
  needs the SDK stage emulated under QEMU (slow, and the .NET SDK is known to crash under it). A
  multi-architecture image, which isn't needed for one deployment target.

## R4. Network (system design section 9.2)

- **Decision:**
  - **VPC:** `ec2.Vpc`, `10.0.0.0/16`, `maxAzs: 2`, with `subnetConfiguration` in the order
    `public` (PUBLIC, /24), `app` (PUBLIC in the assignment variant, PRIVATE_WITH_EGRESS in the
    production variant, /24), `data` (PRIVATE_ISOLATED, /24). The CDK allocates ranges in that order,
    which gives exactly the section 9.2 subnet plan (`10.0.0.0/24` … `10.0.5.0/24`); a test asserts
    each range. `natGateways` is 0 (assignment) or 1 in the first public subnet (production).
    `mapPublicIpOnLaunch` is false on the app subnets: only Fargate's `assignPublicIp` gives a task
    an address.
  - **Route tables:** the CDK creates one route table per subnet, public subnets included. Section
    9.2 drew one shared `rt-public`; the design table is updated to `rt-public-a` and `rt-public-b`
    with identical routes. Sharing one would need hand-written `CfnSubnetRouteTableAssociation`s for
    no security or cost difference.
  - **Gateway endpoints:** S3 and DynamoDB, associated with the app subnets only.
  - **Security groups**, exactly section 9.2's table:
    - `alb-sg`: inbound TCP 80 from the CloudFront origin-facing prefix list; outbound TCP 8080 to
      `svc-sg` only.
    - `svc-sg`: inbound TCP 8080 from `alb-sg` and from itself; outbound all (ECR, Secrets Manager,
      EventBridge, SQS, CloudWatch, RDS).
    - `db-sg`: inbound TCP 5432 from `svc-sg`; no outbound rule.
  - **The prefix list ID** differs per region, and a synthesis-time lookup needs credentials. An
    `AwsCustomResource` calls `ec2:DescribeManagedPrefixLists` for
    `com.amazonaws.global.cloudfront.origin-facing` at deploy time and returns the ID. That API has
    no resource-level permissions, so it is one of the listed wildcard exceptions (R11). The list
    counts as about 55 rules against the default quota of 60 rules per security group, so `alb-sg`
    holds that one inbound rule only.
  - **NACLs:**
    - `nacl-data` (both data subnets): inbound 100 allow TCP 5432 from `10.0.2.0/23`; outbound 100
      allow TCP 1024–65535 to `10.0.2.0/23`. Everything else falls to the NACL's implicit deny.
    - `nacl-app` (assignment variant only): inbound 100 allow TCP 8080 from `10.0.0.0/22`, 110 deny
      TCP 8080 from `0.0.0.0/0`, 120 allow TCP 1024–65535 from `0.0.0.0/0` (return traffic from
      AWS APIs, ECR and RDS); outbound 100 allow all. NACLs don't filter traffic to the VPC's DNS
      resolver, so no UDP rule is needed.
    - Production variant: default NACL on the app subnets, as section 9.2 states.
  - **The variant** comes from the context value `egress` (`public`, the default, or
    `nat-gateway`). Any other value stops synthesis with a message naming both (FR-006).
- **Rationale:** the built-in `Vpc` construct gives the planned ranges, route tables and the NAT
  Gateway switch with the least hand-written networking, and assertions pin every range and rule so
  a CDK upgrade can't silently move them.
- **Alternatives considered:** hand-written `CfnVPC` and subnets (more code for the same result); a
  synthesis-time `PrefixList.fromLookup` (breaks credential-free synthesis in CI); a hard-coded
  prefix-list ID per region (wrong in any region not in the table).

## R5. Edge: CloudFront, S3 and the ALB (D3)

- **Decision:**
  - **Bucket:** private, all public access blocked, SSL enforced, S3-managed encryption, no
    versioning, `autoDeleteObjects` with `RemovalPolicy.DESTROY`.
  - **Distribution:** price class 100 (North America and Europe, the cheapest), HTTP/2 and HTTP/3,
    the default `*.cloudfront.net` certificate, default root object `200.html`.
    - **Default behavior `/*`:** S3 origin through Origin Access Control
      (`S3BucketOrigin.withOriginAccessControl`), `CachingOptimized`, redirect HTTP to HTTPS, the
      managed security-headers response policy, and a CloudFront Function (`cloudfront-js-2.0`) on
      viewer request that rewrites every URI whose last segment has no `.` to `/200.html`
      (`/habits/team` → `/200.html`; `/_app/immutable/x.js` unchanged).
    - **Behavior `/api/*`:** HTTP origin on the ALB's DNS name, port 80, HTTP only, all methods,
      `CachingDisabled` with `AllViewerExceptHostHeader`, which forwards every viewer header
      (including `Authorization`, `X-Correlation-ID` and `traceparent`) and the query string, plus
      the origin custom header `X-Origin-Verify`. AWS documents that the `AllViewer` policies forward
      `Authorization` when caching is disabled, but older guidance and user reports conflict for
      `GET`. The cloud check asserts an authenticated `GET` (`/api/identity/me`) succeeds. If it
      doesn't, the fallback is a custom cache policy with all TTLs at 0 except a maximum of 1 second
      and `Authorization` in the cache key, which CloudFront always forwards.
  - **Upload:** `BucketDeployment` from `frontend/web/build` with `prune: true`, 512 MB of memory and
    `distributionPaths: ['/*']`, so every deployment invalidates the cache and visitors get the new
    entry page at once (FR-017). The hashed files under `_app/immutable/` keep their long cache
    lifetimes.
  - **ALB:** internet-facing, in the public subnets, `alb-sg`, HTTP listener on 80 whose default
    action is a fixed `403`. One listener rule per service, each with two conditions: the
    `X-Origin-Verify` header equals the secret, and the path matches `/api/<prefix>` or
    `/api/<prefix>/*` (habits and challenges need the bare prefix too, as the local gateway's exact
    matches show). Target groups are IP targets on 8080, health-checked on `/health` every 15 s,
    healthy after 2 checks, with a 10 s deregistration delay.
  - **The origin secret in both places** is a CloudFormation dynamic reference
    (`{{resolve:secretsmanager:…}}`, what `secretValue.unsafeUnwrap()` renders), so the template
    and `cdk.out` never hold the value. It is visible to operators in the CloudFront and ELB
    consoles; that's inherent to D3.
- **Rationale:** this is D3 as decided; the items above are the settings that make it work for a
  single-page app with an API behind the same origin.
- **Alternatives considered:** S3 static website hosting (needs a public bucket); a Lambda@Edge
  rewrite (slower, regional replication, more expensive than a CloudFront Function); custom error
  responses mapping 403 and 404 to `200.html` (also turns real API 403 and 404 responses into the
  app's HTML, unless scoped per origin, which CloudFront can't do).

## R6. Compute: ECS Fargate services

- **Decision:**
  - **Cluster:** one, `teampulse`, Container Insights off (it's billed per metric), with a Service
    Connect default namespace `teampulse.local`, a Cloud Map HTTP namespace.
  - **Task size:** 0.25 vCPU and 0.5 GB, ARM64 (R3), one container per task plus the Service Connect
    agent where it is enabled.
  - **Container:** port 8080; the image `<repository>:<imageTag>`; logs through `awslogs` to
    `/teampulse/services/<service>` (7 days); a health check `wget -qO- http://127.0.0.1:8080/health`
    every 15 s (ECS ignores the image's `HEALTHCHECK`, and busybox `wget` tries `::1` first for
    `localhost`, CLAUDE.md); configuration in [data-model.md](data-model.md) section 6.
  - **Service:** desired 1, minimum healthy 100%, maximum 200%, deployment circuit breaker with
    rollback (FR-005), health-check grace period 120 s (migrations run at startup), `svc-sg`, the app
    subnets, `assignPublicIp` true only in the assignment variant. Execute-command is off.
  - **Scaling:** 1 to 2 tasks, target tracking on CPU at 70%, and for the five services behind the
    ALB also on `ALBRequestCountPerTarget` at 600 requests a minute. Notification scales on CPU only.
  - **Service Connect (D2):** only Habit and Event Tracking take part. Habit is a server with
    discovery and DNS name `habit` on port 8080; Event Tracking is a client. `HabitApi__BaseUrl`
    stays `http://habit:8080`, as locally (FR-021). Leaving the other four out avoids four proxy
    sidecars that nothing calls.
  - **Two copies starting at once** (scaling, or a rolling deployment): EF Core 10 takes a
    database-wide lock around `Migrate()`, so a second copy waits and then finds nothing to apply.
    The initial administrator seeder already ignores a duplicate created by another copy
    (`EnsureInitialAdministratorHandler` catches `DuplicateKeyException`). A quickstart step starts
    two Identity tasks together against the fresh database to confirm. **Outcome (B8, 2026-12-06):**
    both tasks became healthy, the migration set was applied once and one administrator created;
    the service's own task had migrated first, so the empty-schema race is still to be shown (B18).
  - **The OTLP exporter stays off in AWS** (no `OTEL_EXPORTER_OTLP_ENDPOINT`), as D8 decided. Logs go
    to stdout and CloudWatch.
- **Rationale:** these are section 9.2's numbers. Only the two services that use the one synchronous
  call pay for Service Connect.
- **Alternatives considered:** Fargate Spot (about 70% cheaper, but a task can be reclaimed during
  the demo recording); Service Connect on all six (four idle proxies); Cloud Map DNS without Service
  Connect (rejected by D2).

## R7. The relational database and its bootstrap (new decision D31)

- **Decision:**
  - **RDS:** PostgreSQL 18.6, `db.t4g.micro`, 20 GB `gp3`, encrypted with the AWS-managed key,
    single-AZ in a subnet group over both data subnets, `db-sg`, not publicly accessible. A parameter
    group sets `rds.force_ssl = 1` (RDS defaults it on for 15 and later; set explicitly so a test can
    assert it). The master user `teampulse_admin` has a generated secret. Backups are kept 1 day and
    deleted with the instance, with no final snapshot (`RemovalPolicy.DESTROY`, FR-004).
  - **Services connect with `Database__SslMode=Require`**, the library default. That encrypts but
    doesn't verify the certificate, because the images don't hold the RDS CA bundle. Verifying would
    need that bundle in every image or downloaded at startup; inside one VPC, with `db-sg` admitting
    only `svc-sg`, the gain is small. Recorded as a known trade-off.
  - **Creating the per-service databases and users (FR-024)** is a one-off ECS task, `db-bootstrap`,
    run by a CDK custom resource before the services are created:
    - **Image:** `public.ecr.aws/docker/library/postgres:18.6-alpine3.24`, the Docker official image
      mirrored on ECR Public (no Docker Hub rate limits), so nothing is built for it.
    - **Script:** `infra/aws/db-bootstrap/bootstrap.sh`, passed as the container's command. It reads
      the master password and the four service passwords from secrets ECS injects as environment
      variables, connects with `PGSSLMODE=require`, and for each service, idempotently:
      1. creates the role `<service>_svc` with `LOGIN`, or resets its password to the secret's value
         if the role exists;
      2. grants the role to the master user (since PostgreSQL 16, creating a database owned by a role
         requires membership, and the RDS master isn't a superuser);
      3. creates the database `<service>` owned by the role if it is missing (`SELECT … WHERE NOT
         EXISTS … \gexec`, because `CREATE DATABASE` can't run inside a `DO` block);
      4. revokes `CONNECT` from `PUBLIC` and grants it to the role.

      It never logs a password.
    - **Runner:** a CDK `Provider` with two handlers outside the VPC: `onEvent` calls `ecs:RunTask`
      on Create and Update; `isComplete` calls `ecs:DescribeTasks` every 15 s until the task stops,
      succeeding on exit code 0 and failing with the stop reason otherwise (15-minute timeout). A
      change of the script's hash or of a secret's ARN triggers an Update, which re-runs the script.
      Delete does nothing; the database goes with the instance.
    - **Placement:** the app subnets, `svc-sg` (which `db-sg` already admits), a public address in
      the assignment variant so it can pull its image and read its secrets. Its execution role reads
      the master secret and the four service secrets; its task role has no permissions. Only this
      task ever sees the master password.
    - **Ordering:** every service depends on the custom resource, so no service starts before its
      database and user exist.
- **Rationale:** RDS for PostgreSQL has no Data API, and the database is (rightly) unreachable from
  outside the VPC. Lambdas outside the VPC can't reach it, and a Lambda inside the VPC would, in the
  assignment variant, have no route to Secrets Manager or ECS without paid interface endpoints (the
  reasoning of D14). A Fargate task in the app tier has both.
- **Alternatives considered:**
  - **An init container in each service's task**, sharing the master secret with all four tasks:
    breaks least privilege (Principle VI).
  - **A VPC-attached custom-resource Lambda:** no egress in the assignment variant without interface
    endpoints (~$0.24/day each).
  - **The services creating their own database** with elevated credentials: same objection as the
    init container.
  - **A manual `psql` step in the guide:** the database is unreachable from the deployer's machine by
    design, and FR-001 forbids manual steps.

## R8. Secrets and the token signing key (new decision D32)

- **Decision:** every secret is generated inside the account at first deployment, lives in Secrets
  Manager under a CDK-generated name, and reaches its one consumer as an ECS secret (an environment
  variable that ECS resolves at task start; the task definition holds only the ARN).

  | Secret | Generated by | Content | Read by |
  |---|---|---|---|
  | RDS master | RDS (`Credentials.fromGeneratedSecret`) | `username`, `password`, … | `db-bootstrap` |
  | `<service>` database (4) | Secrets Manager `generateSecretString` | `{"username":"<service>_svc","password":…}`, 32 alphanumeric characters | the service (`Database__Password` from `password`), `db-bootstrap` |
  | Signing key | custom resource `SigningKeyPair` | an RSA 2048 private key, PKCS#8 PEM | Identity (`Auth__PrivateKeyPem`) |
  | Initial administrator | `generateSecretString` | 32 alphanumeric characters (Identity accepts 12 to 128) | Identity (`InitialAdmin__Password`), and the deployer through the guide (FR-035) |
  | Origin header | `generateSecretString` | 32 alphanumeric characters | CloudFront and the ALB rules, as dynamic references (R5) |

  - **`SigningKeyPair`** (custom resource, handler outside the VPC): on Create it generates the key
    pair with `node:crypto` and writes the private key into a secret the stack created with a
    placeholder value; on Update it reads the secret and derives the public key from it again; on
    Delete it does nothing. It returns only the public key, which reaches the five public services
    as the plain environment variable `Auth__PublicKeyPem` (D5: the public key is configuration).
    Its role can read and write that one secret.
  - **Stable across redeploys (FR-034):** every value is generated once, at creation. A redeploy
    never regenerates one. Only destroy and deploy again does.
  - **Teardown:** CloudFormation schedules generated secrets for deletion (a recovery window, not
    billed). Because the names are generated, a redeploy never collides with a secret pending
    deletion.
- **Rationale:** Secrets Manager can generate passwords but not key pairs. Generating the key inside
  the account keeps it off the deployer's disk and out of every template and log.
- **Alternatives considered:** generating the key pair with `openssl` in the deployment script and
  uploading it (the key passes through the deployer's machine and shell history, and the public key
  must be fed back as context); Secrets Manager rotation Lambdas (rotation isn't needed for a
  deploy-and-destroy demo); SSM Parameter Store SecureString (the constitution names Secrets
  Manager).

## R9. DynamoDB tables on demand (new decision D33)

- **Decision:** the CDK reads `infra/local/dynamodb/tables.json`, the same file the local dispatcher
  creates its tables from, and creates each table from it: name, key schema, attribute definitions,
  billing mode (`PAY_PER_REQUEST`) and the time-to-live attribute. Point-in-time recovery off, AWS-owned
  encryption, `RemovalPolicy.DESTROY`. A test fails if a table differs from the file.
- **Rationale:**
  - Section 9.2 said "provisioned at low capacity to stay within the free tier". The free tier's 25
    read and 25 write units are shared by all tables, which leaves 5 per table, and the consumers
    write transactionally, which costs twice the units. A walkthrough burst or the cloud check would
    be throttled, and throttling makes event processing slow and lands events in the dead-letter
    queues.
  - On demand costs about $0.625 per million writes and $0.125 per million reads. A demo day is a
    few thousand requests, well under one cent.
  - Reading one file keeps the local and cloud tables identical by construction, as `routing.json`
    does for rules.
- **Alternatives considered:** provisioned capacity at 5/5 per table (throttling, as above);
  provisioned with auto scaling (more resources, and it reacts in minutes, too slowly for a burst).

## R10. Eventing: bus, rules, Lambdas, queues and schedules

- **Decision:**
  - **Bus:** `teampulse`, a custom EventBridge bus.
  - **Rules:** read from `contracts/events/routing.json` at synthesis, after the same checks the
    dispatcher applies (unique names, known targets). One `events.Rule` per entry, named as the
    entry, with the pattern `{ source: [<source>], detail-type: [<detailType>] }` and one target per
    entry target: `LambdaFunction` for `lambda`, `SqsQueue` for `sqs`. `SqsQueue` writes the event
    itself as the message body, the routed-event shape the worker reads (slice 8, research R10).
  - **Schedules:** read from `contracts/events/schedules.json`. One rule on the **default** bus per
    entry with the entry's `expression`, overridable with the context value
    `schedule:<name>` (slice 8's R10 promised this), and one `SqsQueue` target whose input is slice
    8's R10 transformer, built with `RuleTargetInput.fromObject` and `EventField.fromPath('$.id')`,
    `('$.time')`, `('$.account')` and `('$.region')`.
  - **Lambdas:** `NodejsFunction` per consumer, named as in `routing.json` (`streak-processor`,
    `challenge-processor`, `analytics-aggregator`), from `backend/lambdas/<name>/src/handler.ts`,
    export `handler`:
    - `nodejs26.x` (R1), ARM64, 256 MB, 30 s timeout, outside the VPC (D9, D14).
    - **Bundling:** esbuild, ESM output (`.mjs`), target `node26`, source maps with
      `NODE_OPTIONS=--enable-source-maps`, everything bundled, the AWS SDK included, so the function
      runs the pinned 3.1169.0 rather than whatever the runtime ships. A `createRequire` banner,
      because some bundled CommonJS dependencies `require` Node built-ins. esbuild follows the
      workspace link to `@teampulse/lambda-shared`, strips the TypeScript and inlines the
      `with { type: 'json' }` imports of `contracts/events/*.schema.json` and `badges.json`.
    - **Async invoke:** 2 retries, 6-hour maximum event age, `deadLetterQueue` `<name>-dlq` (D22).
      No reserved concurrency: new accounts may have a total of 10, and reserving any lowers the
      unreserved pool below Lambda's minimum.
    - **Settings:** the same environment the dispatcher gives them, minus the local endpoints:
      `EVENT_BUS_NAME`, `<FUNCTION>_TABLE_NAME`, `<FUNCTION>_DEAD_LETTER_QUEUE_URL`, and
      `ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME`. The handlers read their own name from a constant, so
      the deployed function name only has to match for readability.
    - **Logs:** an explicit log group `/aws/lambda/<name>`, 7 days, so CloudFormation owns it and
      deletes it.
  - **Queues** (as `infra/local/elasticmq/elasticmq.conf`): `notification` (visibility 60 s, receive
    wait 20 s, redrive to `notification-dlq` after 5 receives, 4-day retention), `notification-dlq`
    and the three `<function>-dlq` (14-day retention). All SQS-managed encryption (SSE-SQS), which
    EventBridge can write to without a key policy.
- **Rationale:** the shared files are the single definition of routing and schedules (section 4.3,
  D28), and bundling keeps the deployed code exactly the code that the dispatcher runs locally.
- **Alternatives considered:** deploying the `.ts` sources unbundled (Lambda resolves a handler only
  from `.js`, `.mjs` or `.cjs`, and the cross-folder JSON imports and workspace link would have to be
  copied into the package); a Lambda layer for the shared module (versioning overhead for three
  functions); EventBridge target-level retry and dead-letter settings instead of the function's async
  invoke settings (D22 chose the function's).

## R11. Least-privilege roles

- **Decision:**
  - **Execution role per service:** pull from its own repository (plus the `ecr:GetAuthorizationToken`
    call, which has no resource), write to its own log group, read its own secrets. The CDK grants
    these from the task definition; a test compares them with [data-model.md](data-model.md)
    section 8.
  - **Task roles** match section 9.2's table, action by action:
    - **Identity:** none.
    - **Habit:** `events:PutEvents` on the bus.
    - **Event Tracking:** the same, plus `dynamodb:GetItem` and `dynamodb:Query` on
      `tracking-streaks`.
    - **Challenge:** the same on `challenge-progress`.
    - **Insight:** `dynamodb:GetItem` and `dynamodb:Query` on both `insight-*` tables.
    - **Notification:** `sqs:ReceiveMessage`, `sqs:DeleteMessage` and `sqs:ChangeMessageVisibility`
      on `notification`; `sqs:SendMessage` on `notification-dlq`; `dynamodb:GetItem`,
      `dynamodb:PutItem`, `dynamodb:UpdateItem`, `dynamodb:DeleteItem` and `dynamodb:Query` on
      `notification-reminders`; `logs:CreateLogStream` and `logs:PutLogEvents` on
      `/teampulse/notifications`. No read on any log group.

    These are the calls the code makes (a scan of `*Async` SDK calls in each service and in
    `TeamPulse.BuildingBlocks.DynamoDb`, whose warm-up is a `GetItem`).
  - **Lambda roles:** basic logging to their own log group; read and write on their own tables
    (`GetItem`, `PutItem`, `UpdateItem`, `DeleteItem`, `Query`, `ConditionCheckItem` and the
    transactional write, which DynamoDB authorizes per item action); `sqs:SendMessage` on their own
    dead-letter queue; `events:PutEvents` on the bus only for `streak-processor` and
    `challenge-processor`, the two that publish. `analytics-aggregator` writes both insight tables,
    which both belong to Insight (D9).
  - **Wildcard exceptions (FR-038)**, each listed in a test:
    - `ecr:GetAuthorizationToken`, which has no resource-level permissions.
    - `ec2:DescribeManagedPrefixLists`, the prefix-list lookup (R4), which has none either.
    - The `ecs:DescribeTasks` of the bootstrap runner, scoped by an `ecs:cluster` condition.
    - The CDK's own `BucketDeployment` and `autoDeleteObjects` handlers, scoped by the CDK to the
      bucket.
- **Rationale:** section 9.2 already defines the permissions; the work is to make them exact and
  keep them exact with a test.
- **Alternatives considered:** the CDK's `grantReadWriteData` and similar helpers as they are, which
  add `BatchWriteItem`, `Scan` and `DescribeTable` that nothing calls.

## R12. Observability: log groups, alarms and the dashboard

- **Decision:**
  - **Log groups**, all 7-day retention and `RemovalPolicy.DESTROY`: `/teampulse/services/<service>`
    (6), `/aws/lambda/<function>` (3), `/teampulse/notifications` (D27, written only by the
    Notification task role, read by no role), `/teampulse/ecs/task-stops`.
  - **Metric filters:**
    - `AuthFailures` (namespace `TeamPulse`) on each of the five public services' log groups, pattern
      `{ $.eventName = "auth_failed" }`. `TeamPulseJsonFormatter` writes `eventName` only for
      catalog events.
    - `ServiceRestarts` on `/teampulse/ecs/task-stops`. An EventBridge rule on the default bus
      matches `aws.ecs` `ECS Task State Change` for the cluster with `lastStatus` `STOPPED` and
      `stopCode` `EssentialContainerExited` or `TaskFailedToStart`, with the log group as target. A
      rolling deployment stops tasks with `ServiceSchedulerInitiated`, so it doesn't count as a
      restart.
  - **Alarms**: section 6's seven kinds as ten alarms, which is exactly the free tier's ten alarm
    metrics. Thresholds are in [data-model.md](data-model.md) section 10. The four dead-letter queues
    get one alarm each, so the alarm names the failing consumer (D22's reasoning). Lambda errors use
    the account-wide `AWS/Lambda` `Errors` metric (one metric), not one alarm per function. No SNS
    topic: alarms change state on the dashboard and in the console, which is what the demo shows.
  - **Dashboard** `TeamPulse`: one row per alarm kind, plus ECS CPU and memory per service and Lambda
    invocations and durations.
  - **Saved Logs Insights query** "Follow a correlation ID" across the service, Lambda and
    notification log groups (FR-042). It's free and it's what the demo uses.
- **Rationale:** section 6 fixes the alarm list; these are the cheapest mechanisms that provide it.
- **Alternatives considered:** Container Insights for restarts (billed per metric and task); one
  alarm per Lambda (three alarm metrics over the free tier); an alarm on all the dead-letter queues
  through metric math (billed per metric anyway, and it hides which consumer fails).

## R13. Tags, names and teardown

- **Decision:**
  - A CDK `Tags.of(app).add('project', 'teampulse')` on everything, so the leftovers report can list
    by tag (FR-007).
  - **Fixed names** where a name is part of the design or the code's defaults: the bus, the rules,
    the queues, the Lambdas, the tables, the log groups and the ECR repositories (`teampulse/<service>`),
    the cluster. Only one deployment per account and region is supported (spec assumptions).
    **Generated names** for secrets, roles, the bucket and the ALB, so a redeploy never collides with
    something pending deletion.
  - **Removal policy `DESTROY` everywhere**, `emptyOnDelete` on the repositories and
    `autoDeleteObjects` on the bucket. A test fails on any `Retain` or `Snapshot` deletion policy.
  - **Leftovers** (`npm run leftovers -w @teampulse/aws`, also the last step of `destroy`): lists
    resources tagged `project=teampulse` through the Resource Groups Tagging API, plus the kinds that
    can escape a tag: load balancers, NAT gateways, public IPv4 addresses, RDS instances, RDS
    snapshots that are TeamPulse's (tagged, or from a `teampulse-*` instance, so another project's
    snapshots in the account don't count), ECR repositories, S3 buckets with the stack prefix, and log groups under `/teampulse/`
    or `/aws/lambda/TeamPulse-`. It exits non-zero if any exists (SC-008). The CDK bootstrap stack
    (`CDKToolkit`) is reported separately as account preparation, not as a leftover.
- **Rationale:** tag-based listing is the only cheap way to prove an empty account, and the provider
  functions' log groups are the one known leak in CDK teardowns.
- **Alternatives considered:** AWS Config or Resource Explorer (both need setup in the account and
  Config costs money); trusting `cdk destroy` alone (it misses the implicit Lambda log groups).

## R14. Verification without credentials: tests and CI

- **Decision:** `infra/aws/test/` runs with `node --test`, synthesizing the app in-process with
  `aws-cdk-lib/assertions`:
  - **Network:** both variants. Every range, route and default route, the NAT Gateway only in
    production, task public addresses only in assignment, NACL entries in order, the three security
    groups exactly (FR-043, Story 6).
  - **Edge:** the bucket's public access blocked and OAC used, the function attached only to the
    default behavior, the `/api/*` behavior uncached with its policies and origin header, ALB rules
    and their conditions.
  - **Data:** RDS settings (engine version, class, encryption, `rds.force_ssl`, not public, no
    snapshot on delete), every table equal to `tables.json`.
  - **Eventing:** one rule per `routing.json` entry and nothing else on the bus, with identical
    pattern and targets; one scheduled rule per `schedules.json` entry with the transformer; each
    Lambda's runtime, architecture, async config and dead-letter queue; the queues as in
    `elasticmq.conf`.
  - **IAM:** every role's statements against the expected table, and the wildcard exceptions list.
  - **Secrets:** no template holds a `SecretString` literal, a PEM block or a value from the
    generated-secret templates; every reference to a secret value is a dynamic reference or an ECS
    secret.
  - **Monitoring:** ten alarms, their metrics and thresholds; the dashboard has a widget per alarm.
  - **Hygiene:** every taggable resource carries `project=teampulse`; no `Retain` deletion policy.
  - **The bootstrap script** runs against a `postgres:18.6` container (`testcontainers`, as the
    Lambdas' tests) with a master user that has `CREATEROLE` and `CREATEDB` but isn't a superuser, like
    RDS. It is run twice to prove idempotence, then each service user's access is checked (only its
    own database).
  - **The reminder message** that `npm run reminders` sends equals slice 8's transformer output for
    the same id and time.
  - **Tests need a frontend build** for `BucketDeployment`'s asset; they point it at a fixture folder
    through the context value `frontendBuildPath`, so `npm test` doesn't depend on build order.

  CI (`.github/workflows/ci.yml`, Node job): `npm run lint` already type-checks the new workspace and
  `npm test` runs its tests; one step is added, `npx cdk synth --all -q` for each variant with
  `-c imageTag=ci`, which also proves the Lambdas bundle. No AWS credentials and no deployment
  (FR-044).
- **Rationale:** assertion tests give each requirement of section 9.2 a check that runs on every
  push. Only behaviour that needs the cloud is left to the cloud check (R15).
- **Alternatives considered:** whole-template snapshot tests (they break on every CDK upgrade and say
  nothing about intent); `cdk-nag` (useful, but its AWS Solutions rules flag deliberate choices such as
  HTTP to the ALB and single-AZ RDS, so it would need a suppression per rule, which is noise for this
  scope).

## R15. Verification in the cloud

- **Decision:** `npm run verify -w @teampulse/aws` runs from the deployer's machine:
  1. It reads the stack outputs (CloudFormation), the administrator password (Secrets Manager) and
     the tasks' public addresses (ECS `ListTasks` and `DescribeTasks`, then EC2
     `DescribeNetworkInterfaces`).
  2. It runs the smoke harness's new named-only check, `cloud`, on the host (`node
     infra/local/smoke/src/main.ts cloud`) with that context in environment variables (contract
     [cloud-verification.md](contracts/cloud-verification.md)).
  - **The `cloud` check** reuses the smoke clients against `GATEWAY_URL=https://<id>.cloudfront.net`:
    - sign-in as the administrator;
    - create a team, three members and a manager;
    - the walkthrough's steps;
    - streak, own progress, `first-step`, the leaderboard and the team analytics bucket within 10 s
      (SC-003);
    - the manager refused on every individual endpoint (Story 3);
    - an authenticated `GET` through CloudFront (R5);
    - a deep link answered with the app;
    - notification entries for the members, read from `/teampulse/notifications` with CloudWatch
      Logs `FilterLogEvents` and checked against `notification-entry.schema.json`;
    - a reminder run for today, through the same sender as `npm run reminders`;
    - the probes: the ALB's own address and each task's public address on 8080 refused or timed out
      within 5 s.
  - **Changes to the smoke workspace:** `identity-client.ts` takes `INITIAL_ADMIN_PASSWORD` from the
    environment when it is set (it reads the secret file otherwise), and `@aws-sdk/client-cloudwatch-logs`
    3.1169.0 is added for the entry reader. Nothing local-only (`bus-seed`, `/_local/*`, Loki, the
    secrets folder) is used by `cloud`.
  - **The reminder run on demand** (`npm run reminders -w @teampulse/aws -- --date YYYY-MM-DD`)
    sends the message the scheduled rule would have sent at the schedule's time on that date, with a
    new UUID, to the `notification` queue. It's the cloud's stand-in for the local
    `/_local/schedules/{name}/run` (spec assumptions).
  - **Database probe:** the RDS endpoint resolves to a private address, unreachable from outside by
    routing. The check asserts the address is in `10.0.4.0/23` instead of trying to connect.
- **Rationale:** reusing the smoke clients keeps one implementation of every API call; only the
  edges that need AWS APIs live in the CDK workspace.
- **Alternatives considered:** a separate client library in `infra/aws` (duplicates the smoke
  clients); running the cloud check inside a Compose container (it would need AWS credentials passed
  into Docker).

## R16. Documentation and the network diagram

- **Decision:**
  - `docs/deployment/aws.md`, the deployment guide: prerequisites (AWS CLI v2, Docker with `buildx`,
    Node 26, an account and region), the one-time preparation (`cdk bootstrap`, a new account's
    limits, and CloudFront's account verification for new accounts, below), deploy, the
    administrator password (`aws secretsmanager get-secret-value` with the `AdminPasswordSecretArn`
    output), verify, a reminder run, the alarms and how to provoke each, teardown and leftovers, the
    cost table, and troubleshooting.
  - `docs/deployment/screenshots/README.md`: the checklist of Story 7 scenario 3, one line per
    screenshot with the console page and what it must show. The screenshots go in the same folder.
  - A **Cloud deployment** section in `README.md` (FR-047): the stand-in mapping from section 9.1,
    the links, cost, and deploy-then-destroy.
  - `docs/architecture/aws-architecture.drawio`: two public route tables and the stack boundaries,
    after the decisions in this phase.
  - **Account limits in the guide:**
    - Fargate On-Demand vCPU: at least 4 (6 tasks at 0.25 vCPU, up to 12 while scaling or deploying).
    - Lambda concurrency: the default 10 of a new account is enough.
    - New accounts can be refused CloudFront distributions until AWS verifies the account; the guide
      says to open a support case if `CreateDistribution` fails that way.
- **Rationale:** these are the graded deliverables the spec lists (FR-046 to FR-049).
- **Alternatives considered:** putting the guide in the README (too long; the README links it).

## R17. Cost

- **Decision:** the section 9.3 estimate stands, adjusted for ARM64 Fargate (about 20% cheaper) and
  on-demand DynamoDB (under a cent a day here). About **$3.3–3.8 a day** for the assignment variant
  running 24 hours (SC-009). Section 9.3 is updated with both changes.
- **Rationale and alternatives:** see R3 and R9. Scaling every service to zero between sessions was
  considered and rejected: the ALB, RDS and public addresses cost most, and they keep running; the
  policy remains destroy after use.

## R18. Code organization: one folder per service, one AWS service per file (FR-050 to FR-053)

- **Decision** (from the 2026-12-05 clarifications):
  - **Folders:**
    - `src/services/<service>/` holds everything one microservice gets in AWS, one file per AWS
      piece.
    - `src/platform/<area>/` holds the shared infrastructure, one AWS service per file, in five
      areas: network, data, events, edge, monitoring. Two small areas, `registry` and `compute`,
      hold the repositories and the cluster.
    - `src/building-blocks/` holds the service-agnostic constructs the services are made from.
    - `src/stacks/` only composes: each stack creates the platform pieces or service folders it
      deploys, and passes values between them.
  - **SOLID, concretely:**
    - **Single responsibility:**
      - A file sets up one AWS piece. For example, `services/tracking/permissions.ts` holds
        Event Tracking's task and execution roles and nothing else.
      - A stack holds no resource logic.
    - **Open/closed:**
      - The building blocks (`FargateService`, `LoadBalancerRoute`, `ServiceScaling`,
        `ConsumerFunction`) take everything service-specific as properties and never change for
        a new service.
      - Adding a service is a new folder plus one line in `services-stack.ts`.
    - **Liskov substitution:** every service class implements `TeamPulseService` (its ECS
      service, log group and, for the five public ones, its target group). `Monitoring` and the
      alarms treat all six the same way.
    - **Interface segregation:**
      - Each service folder has a `dependencies.ts` with a typed interface listing exactly the
        shared resources it uses (data model section 13). Event Tracking's lists the bus,
        `tracking-streaks`, its database secret, the database endpoint, the public key and the
        runtime and route basics; nothing else.
      - Two shared interfaces carry the common parts: `ServiceRuntime` (cluster, app subnets,
        `svc-sg`, the public-address flag, the image tag) and `PublicApiRoute` (the listener and
        the origin header secret).
    - **Dependency inversion:**
      - Service folders and building blocks depend on CDK interfaces (`IEventBus`, `ITable`,
        `ISecret`, `IRepository`, `IQueue`, `ICluster`), never on stack classes.
      - Only `bin/teampulse.ts` and the stacks know which concrete resource fills which
        dependency.
  - **Lambdas** live with the service that owns them (D9): `services/tracking/streak-processor.ts`,
    `services/challenge/challenge-processor.ts`, `services/insight/analytics-aggregator.ts`. Each
    declares its own dependencies interface and is built on `ConsumerFunction`. They are still
    deployed in the `Eventing` stack (D30), which instantiates them; the rules file
    (`platform/events/routing-rules.ts`) receives a function-by-name map, so it doesn't import any
    service.
  - **Comments (FR-052):**
    - Every file starts with a one- or two-line comment saying what it sets up and the requirement
      or decision it implements.
    - Every exported class, interface, function and property has a TSDoc comment of one or two
      lines.
    - Inline comments appear only on non-obvious AWS settings, for example `// D3: CloudFront's
      ranges only` on the `alb-sg` rule, or `// NACLs are stateless: return traffic` on the
      ephemeral rule.
    - `test/doc-comments.test.ts` uses the TypeScript compiler API (TypeScript 6 is already in the
      root workspace) to fail on a source file without a header comment, or an exported
      declaration without a TSDoc comment. Reviews enforce brevity, as for C#.
  - **Tests per service (FR-053):** `test/services/<service>.test.ts` builds one service in an
    otherwise empty test stack, with stand-in resources (`Table.fromTableName`,
    `EventBus.fromEventBusName`, `Secret.fromSecretNameV2`, a test VPC and cluster). It asserts
    that service's environment, secrets, permissions, route and scaling. The whole-app tests stay
    for cross-cutting checks: IAM wildcards, secrets in templates, tags, removal policies, the
    routing and schedule equality.
- **Rationale:**
  - The owner asked for explanatory CDK that follows SOLID, with each service's setup separate.
  - A per-service folder makes each service's AWS footprint readable in one place, which also
    serves the demo walkthrough.
  - Narrow dependency interfaces make the least-privilege boundary (Principle II, Story 3) visible
    in the type system: a service file can't grant itself a table it wasn't given.
- **Alternatives considered:**
  - **The earlier plan's single generic construct driven by a catalogue table:** less code, but a
    service's setup is split between the table and the generic code, which the owner rejected.
  - **One stack per service:** six more stacks, cross-stack exports between them, and slower
    deployments, for no gain in readability over folders.
  - **Lambdas in a separate `consumers/` folder:** hides which service owns which function, which
    D9 makes a rule.

## Implementation outcomes (tasks T103)

What building the app settled or changed, against the decisions above. The cloud-only questions
(R5's `Authorization` header through CloudFront, R6's concurrent start) are answered by quickstart
Part B and recorded in `validation.md`.

- **R1, runtime and imports.** ESM with named imports from `aws-cdk-lib` submodules works under
  Node's type stripping. The workspace stays `"type": "module"`, and no CommonJS fallback was
  needed.
  - `cdk.json` holds the feature flags `cdk init` 2.278.0 writes. The tests read them from
    `cdk.json`, so they synthesize exactly what the CLI does.
  - Two flags matter here:
    - `defaultCrossStackReferences: "weak"` makes cross-stack values `Fn::GetStackOutput` rather
      than exports, so a consumer stack never blocks a producer's update.
    - `annotationsInValidationReport` makes one error annotation fail the whole app's synthesis.
  - **PostgreSQL:** `PostgresEngineVersion` stops at `VER_18_3`, so the version is
    `PostgresEngineVersion.of('18.6', '18')`.
  - **Lambda runtime:** `Runtime.NODEJS_26_X` exists. The custom-resource handlers follow the same
    `lambdaRuntime` setting as the consumers.
- **R2, order of a deployment.**
  - **The frontend build moved first.** Synthesis of any stack reads the static build
    (`frontendBuildPath`), so `deploy` builds the frontend (with `TEAMPULSE_VERSION=<tag>`) before
    the first `cdk deploy`, not after the images.
  - **The Registry deploy carries `-c imageTag=<tag>` too.** Without it, the Services stack's
    error annotation fails the whole app.
  - **`destroy` synthesizes with stand-in values.** It passes `-c imageTag=destroy` and the test
    fixture as the build, because it deletes stacks and uploads nothing.
- **R7.**
  - **No brace expansions in the bootstrap script.** It runs embedded in the task definition's
    command, and CloudFormation's validation reads `${...}` as an `Fn::Sub` variable, so the script
    avoids that syntax (E1029).
  - **The master grants itself `SET` on each service role.** On PostgreSQL 16 and later,
    `CREATE DATABASE … OWNER` needs the `SET` option on the owner role. A non-superuser with
    `CREATEROLE` (the RDS master) is made a member of each role it creates, but with `SET FALSE`. So
    the script checks `pg_has_role(…, 'SET')` and runs `GRANT … WITH SET TRUE`. The container test
    (`test/db-bootstrap.test.ts`) found this. It enforces passwords on TCP, because the image trusts
    loopback connections.
- **R8, the signing key.** The signing-key secret is created with a generated placeholder rather
  than a literal, so no template holds a value. `SigningKeyPair` replaces the placeholder with an
  RSA key on create, and keeps any valid key on update.
- **R11, wildcards and scoping.**
  - **The only `Resource: "*"` statements:**
    - `ecr:GetAuthorizationToken` and `ec2:DescribeManagedPrefixLists`, as planned;
    - `cloudfront:CreateInvalidation` and `cloudfront:GetInvalidation` on `BucketDeployment`'s own
      handler, which the CDK forces.
  - **`DescribeTasks` needs no wildcard.** It is scoped to `task/<cluster>/*`.
  - **The task-stop rule uses a native log resource policy.** Its log group target would have
    brought an `AwsCustomResource` with `logs:PutResourcePolicy` on `*` and a log group retained
    for two years. The rule instead uses a plain target and a native `AWS::Logs::ResourcePolicy`.
  - `test/app/iam.test.ts` lists the exceptions.
- **R13, tags, removal and leftovers.**
  - **`applyProjectHygiene` applies three things to the app:**
    - the `project` tag;
    - an aspect that tags the CDK's raw provider roles and functions, which the `Tags` aspect
      can't reach;
    - `RemovalPolicies.of(app).destroy()`.
  - **`leftovers` needs three more clients.** Listing untagged load balancers, RDS instances,
    snapshots and buckets needs `client-elastic-load-balancing-v2`, `client-rds` and `client-s3`.
    The prerequisite check uses `client-sts` for `get-caller-identity`. All four are pinned at
    3.1169.0 like the others.
- **R15, the cloud check.**
  - **Lazy SDK imports.** `checks/cloud.ts` imports the AWS SDK only when it runs, because the
    Compose smoke image loads every check and has no `node_modules`.
  - **One reminder message builder.** It lives in the smoke harness (`src/reminder-message.ts`),
    and `scripts/reminders.ts` re-exports it, so the check, the script and the template test share
    one builder.
- **R18, files.** The plan's layout holds. Two additions:
  - `src/building-blocks/project-hygiene.ts`;
  - `src/handlers/` for the two custom-resource handlers.

  The scripts share `scripts/aws.ts` (checks, outputs, exit codes) and `scripts/images.ts`.
