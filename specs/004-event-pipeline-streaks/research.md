# Research: Event Pipeline and Streaks

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

Versions were checked on 2026-11-30 against nuget.org and npmjs.com. The rule from slice 2 still
applies: a pin must be a stable release at least two weeks old (published on or before
2026-11-16).

## R1. New pins

**.NET:**

| Component | Pin | Notes |
|---|---|---|
| `AWSSDK.DynamoDBv2` | `4.0.110.3` (2026-11-10) | Tracking's streak reads (R8). It needs `AWSSDK.Core` `[4.0.103, 5.0.0)`, the same Core that `AWSSDK.EventBridge` `4.0.101.12` already brings in, so no Core pin is needed. `4.1.0` and later start the `4.1` line, need `AWSSDK.Core 4.1.x` and are less than two weeks old |
| `Testcontainers.DynamoDb` | `4.16.0` | Same release as `Testcontainers.PostgreSql`. Referenced by `TeamPulse.BuildingBlocks.Testing`, like the Postgres fixture (R14). `4.17.0` exists but nothing needs it |

**Node.js** (all in the new `backend/lambdas/*` workspaces and the dispatcher):

| Component | Pin | Notes |
|---|---|---|
| `@aws-sdk/client-dynamodb`, `@aws-sdk/lib-dynamodb` | `3.1169.0` (2026-11-13) | The streak store (R6). One version for every `@aws-sdk/*` client, so the shared `@smithy/*` packages dedupe |
| `@aws-sdk/client-eventbridge` | `3.1169.0` | Publishing `StreakUpdated` (R4) |
| `@aws-sdk/client-sqs` | `3.1169.0` | Dead-lettering, in the consumer and the dispatcher (R3) |
| `ajv`, `ajv-formats` | `8.20.0`, `3.0.1` (unchanged) | Already the dispatcher's. The consumer module validates envelopes and `data` with them (R4) |
| `@opentelemetry/api` | `1.10.0` (2026-10-20) | The only telemetry dependency of the Lambda code (R11) |
| `@opentelemetry/sdk-trace`, `@opentelemetry/context-async-hooks`, `@opentelemetry/resources`, `@opentelemetry/sdk-logs` | `3.1.1` (2026-11-09) | The dispatcher only: it hosts the Lambdas locally and exports their spans and logs (R11). OpenTelemetry JS 3.x merged `sdk-trace-base` and `sdk-trace-node` into `sdk-trace`. Its peer range is `@opentelemetry/api >=1.10.0 <1.11.0` |
| `@opentelemetry/exporter-trace-otlp-http`, `@opentelemetry/exporter-logs-otlp-http` | `0.301.2` (2026-11-12) | OTLP over HTTP to the collector's existing `4318` receiver. They depend on `sdk-trace` and `sdk-logs` `3.1.1` exactly |
| `@opentelemetry/semantic-conventions` | `1.45.0` (2026-11-06) | `service.name` and the messaging attribute names |
| `testcontainers` | `12.2.1` (2026-10-13) | The streak processor's integration tests start DynamoDB Local (R14). `12.2.2` is less than two weeks old. Its `engines` field asks for Node `>= 22.22` |

No new container image: DynamoDB Local 3.3.2 and ElasticMQ 1.7.1 have been in the stack since
slice 2.

**Sources:**
- [AWSSDK.DynamoDBv2 on nuget.org](https://www.nuget.org/packages/AWSSDK.DynamoDBv2)
- [Lambda asynchronous invocation, retries and dead-letter queues](https://docs.aws.amazon.com/lambda/latest/dg/invocation-async.html)
- [EventBridge targets: retry policy and dead-letter queues](https://docs.aws.amazon.com/eventbridge/latest/userguide/eb-rule-dlq.html)
- [Service-specific endpoints in the AWS SDKs](https://docs.aws.amazon.com/sdkref/latest/guide/feature-ss-endpoints.html)
- [DynamoDB `TransactWriteItems`](https://docs.aws.amazon.com/amazondynamodb/latest/APIReference/API_TransactWriteItems.html)

## R2. Routing and delivery in the local dispatcher

- **Decision:** the dispatcher stops at "log the routing outcome" no longer. For every accepted
  entry and every matching target, it starts one independent delivery.
  - **Rule:** `contracts/events/routing.json` gains one rule,
    `activity-logged-to-streak-processor` (`teampulse.tracking` / `ActivityLogged` → Lambda
    `streak-processor`). No other rule is added (FR-002). `HabitCreated`, `HabitCompleted`,
    `HabitArchived` and `StreakUpdated` stay unrouted.
  - **Hosting:** Lambda targets run in the dispatcher's process, as system design section 9.1
    already says. `src/functions.ts` maps each function name to a dynamic import of its workspace
    package (`@teampulse/streak-processor`). At startup every Lambda target named in the routing
    file must have a registered handler; otherwise the dispatcher exits with code 1, as it does
    for an invalid routing file.
  - **Event shape:** the handler receives exactly what EventBridge sends a Lambda: `version: "0"`,
    `id` (the bus event ID returned to the publisher), `detail-type`, `source`,
    `account: "000000000000"`, `time` (accept time), `region` (`AWS_REGION`), `resources: []` and
    `detail` (the parsed envelope). So consumer code is the same in both places (FR-005).
  - **Independence:** `PutEvents` answers as soon as the entries are validated and recorded, as
    EventBridge does. Each delivery is its own promise chain, started after the response. A slow,
    failing or retrying delivery never delays another delivery or another `PutEvents` call
    (FR-003). An invocation is abandoned after `INVOKE_TIMEOUT_MS` (default 10 s, the function's
    timeout in AWS) and counts as a failure.
  - **Restart:** pending deliveries and retries live in memory and are lost when the dispatcher
    restarts. Routing is reloaded from the same baked-in file, and the consumers' processed-event
    records live in DynamoDB Local's volume, so a re-sent event is still a no-op (US3-6). Losing a
    pending retry is a local-only limitation, documented in the README. AWS keeps its async invoke
    queue durably.
- **Rationale:** in-process invocation is what the system design chose (D4, section 9.1), keeps
  the stack at its current container count and memory, and needs no Lambda emulator image. The
  EventBridge-shaped event is the parity boundary that matters: the handler can't tell where it
  runs.
- **Alternatives considered:**
  - **One container per Lambda with the Lambda Runtime Interface Emulator:** true process
    isolation, but one more image, about 100 MB of memory per function and an HTTP hop per
    invocation, for three functions by slice 7.
  - **Deliver before answering `PutEvents`:** couples the publisher's latency to consumers, and a
    failing consumer would make the outbox retry an event the bus already accepted.
  - **A durable delivery queue in ElasticMQ:** survives restarts, but adds a second hop and
    polling to every delivery to cover a case the local stack doesn't need.

## R3. Retries and the dead-letter queue

- **Decision:** mirror Lambda's asynchronous invocation, which is how EventBridge invokes a Lambda
  target.
  - **Retries in AWS (slice 9):** each function's async configuration sets
    `MaximumRetryAttempts: 2` and `MaximumEventAgeInSeconds: 21600` (6 h), and a
    `DeadLetterConfig` points at the function's own SQS queue, `<function>-dlq`. Lambda's delays
    grow (about 1 minute, then 2 minutes). The EventBridge target's own dead-letter queue, which
    catches only delivery failures (throttling, permissions), points at the same queue.
  - **Retries locally:** the dispatcher retries a failed invocation `DELIVERY_RETRY_ATTEMPTS`
    times (default 2, as in AWS) after `DELIVERY_RETRY_BASE_DELAY_MS × 2^(n−1)` (default 2000:
    2 s, then 4 s). The delays are shorter than in AWS, so the smoke checks stay fast (SC-005 asks
    for at most 2 minutes).
  - **Dead-letter message:** the same format as a Lambda function's dead-letter queue. The body is
    the EventBridge event exactly as the function received it. The message attributes are
    `RequestID`, `ErrorCode` and `ErrorMessage` (at most 1 KB). Locally, `ErrorCode` is `"200"`
    for a function error and `"Timeout"` for a timeout. Both the original content and the reason
    are kept (FR-004).
  - **Never-retry failures:** an event that fails the envelope or schema check, has an unsupported
    `schemaVersion`, or reached the wrong consumer can never succeed. A Lambda can't tell its async
    invoker "don't retry", so the shared consumer module sends such an event to the function's
    dead-letter queue itself (`SendMessage`, `ErrorCode: "InvalidEvent"`, `ErrorMessage` naming the
    problem) and then returns normally (FR-004, the spec's edge case). If that `SendMessage` fails,
    the handler throws, and the platform's retries and dead-letter queue take over.
  - **Queues locally:** ElasticMQ creates `streak-processor-dlq` from a mounted
    `infra/local/elasticmq/elasticmq.conf`, so the queue exists whenever ElasticMQ runs (FR-005).
    ElasticMQ keeps messages in memory, so an ElasticMQ restart empties the queue. That is
    documented as a local limitation.
  - **IAM (slice 9):** each Lambda role adds `sqs:SendMessage` on its own dead-letter queue, and
    the function's service principal gets the same for the `DeadLetterConfig`. This is a new row
    in system design section 9.2 (decision D22).
- **Rationale:** the platform retry and dead-letter behaviour is AWS's own, with no custom retry
  code in AWS. Only the local stand-in implements it, with the same message format, so the
  operator reads a dead-lettered event the same way in both places. Sending permanent failures
  straight to the same queue is the only way to skip pointless retries under async invocation.
- **Alternatives considered:**
  - **Lambda `OnFailure` destination instead of `DeadLetterConfig`:** wraps the event in an
    invocation record (`requestContext`, `requestPayload`, `responsePayload`). It's richer, but it
    is a second format to reproduce locally and to read in the smoke checks.
  - **Return success for invalid events and only log them:** they would vanish, against FR-004.
  - **Throw for invalid events too:** three pointless attempts, and in AWS several minutes before
    the operator sees it.
  - **One shared dead-letter queue for all consumers:** simpler to list, but slice 9's alarm
    couldn't say which consumer fails. A queue per function is the AWS default. The consumer is
    also recorded on each message (R16).

## R4. The shared consumer module (`backend/lambdas/shared`)

- **Decision:** a workspace package, `@teampulse/lambda-shared`, that every consumer uses now and
  in slices 6 to 8 (FR-011). Its one entry point is
  `createConsumer({ name, accepts, process })`, which returns the Lambda handler.
  - **`accepts`:** the `(source, detailType, schemaVersion)` triples the consumer handles. Each
    maps to a schema in `contracts/events/`, imported as JSON (`with { type: 'json' }`) so a
    bundler can inline it in slice 9.
  - **The handler's steps:**
    1. **Check** the EventBridge shape, the envelope (`envelope.schema.json`) and `data` (the
       event's schema) with ajv. Any failure → `InvalidEvent` dead-letter (R3), log
       `event_rejected`, return.
    2. **Repeat check:** read the processed-event record (R5). If it exists, publish any outgoing
       events still unsent, log `event_processed` with outcome `duplicate` or `republished`, and
       return.
    3. **Process:** call `process(envelope, context)`. The consumer reads what it needs and
       returns `{ writes, publish }`: DynamoDB transaction items, and the events to publish
       because of this change.
    4. **Commit:** one `TransactWriteItems` with the consumer's writes plus the processed-event
       record, which holds the outgoing events (R5).
    5. **Publish:** `PutEvents` with the outgoing events, then mark the record sent.
  - **Publishing:** the module builds the envelope (`eventId` UUIDv4, `schemaVersion`,
    `occurredAt`, the incoming `correlationId`, and a `traceparent` from the processing span or,
    with no tracing SDK, the incoming one) (FR-010). A `PutEvents` response with
    `FailedEntryCount > 0` is a failure: the handler throws, and the redelivery republishes the
    saved events.
  - **Logging:** a JSON logger with `consumer`, `eventId`, `detailType`, `correlationId` and
    `traceId` on every entry, writing to stdout. The dispatcher can replace the sink (R11). It
    takes no free text from events, because events carry none (Principle I).
  - **Configuration:** every setting is prefixed with the function's name
    (`STREAK_PROCESSOR_TABLE_NAME`, `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL`), because locally all
    functions share the dispatcher's environment. `EVENT_BUS_NAME` is common. AWS endpoints come
    from the SDK's own `AWS_ENDPOINT_URL_<SERVICE>` variables (R9).
- **Rationale:** the envelope check, repeat detection, the consumer outbox, publishing, logging
  and tracing are the same for every consumer. Written once, slices 6 to 8 only write `process`
  functions. System design section 7 already names this module.
- **Alternatives considered:**
  - **Middy or a similar middleware library:** a dependency for a ten-line pipeline, and it still
    doesn't know about the processed-event record.
  - **AWS Lambda Powertools idempotency:** stores its own records with their own key format and
    can't join the consumer's state change in one transaction, which FR-009 requires.

## R5. Repeat detection and the consumer outbox

- **Decision:** one processed-event record per consumer per event, in the consumer's own table,
  written in the same `TransactWriteItems` as the state change, with
  `attribute_not_exists(pk)` as its condition (FR-009). It also holds the events to publish, so
  none can be lost between the commit and `PutEvents` (clarification Q2).
  - **Record:** `pk = PROCESSED#<consumer>#<eventId>`, `sk = PROCESSED`, `processedAt`,
    `expiresAt` (epoch seconds, the table's TTL attribute) and `outgoing`: the full envelopes to
    publish, with their `source` and `detail-type`. `sentAt` is added once the bus accepts them.
    A change that publishes nothing has an empty `outgoing` and is created with `sentAt` set.
  - **Expiry:** 7 days. That is comfortably longer than Lambda's maximum event age (6 h) and
    EventBridge's 24-hour retry window. DynamoDB deletes expired items within about two days.
    The tests check that the attribute is set, not that items disappear, because DynamoDB Local
    doesn't run expiry reliably.
  - **Redelivery:** a record with `sentAt` set → nothing to do (`duplicate`). A record without it
    → publish its `outgoing` envelopes unchanged (same `eventId`s), then set `sentAt`
    (`republished`). The consumer's state is never touched again.
  - **Two copies of one event at once:** the second commit fails its
    `attribute_not_exists` condition. The module re-reads the record and continues as a
    redelivery.
  - **Concurrent changes to the same state:** the consumer's writes carry their own conditions
    (R6). When a transaction is cancelled by one of those, the module runs `process` again on
    fresh reads, up to 3 attempts with 50–150 ms jitter. After that it throws, and the platform
    retries later.
- **Rationale:** this is slice 4's outbox moved to the consumer side. The publish intent commits
  with the change, so a crash in between leaves something to finish rather than a silent loss. It
  extends system design section 4.3's "one `TransactWriteItems` with the marker" rule, so the log
  gets **D21** before any code.
- **Alternatives considered:**
  - **Publish first, then commit (clarification option B):** a `StreakUpdated` could go out for a
    change that then fails to commit.
  - **Accept the loss (option C):** downstream badges and challenge progress would silently miss
    changes.
  - **DynamoDB Streams to publish:** a second Lambda and stream configuration per table, with no
    local stand-in (DynamoDB Local's streams need extra polling code).

## R6. The streak store (`tracking-streaks`)

- **Decision:** one DynamoDB table owned by Event Tracking, keys `pk` and `sk` (both strings), TTL
  attribute `expiresAt`, on-demand locally and provisioned low in AWS (system design 9.2). Three
  item kinds ([data model](data-model.md) sections 1 to 3):
  - **Streak:** `pk = USER#<userId>`, `sk = STREAK#<habitId>`. The values the processor computed,
    plus `version`.
  - **Day status:** `pk = USER#<userId>`, `sk = DAY#<habitId>#<YYYY-MM-DD>`. The consumer's copy
    of one day's status and the time of the change that set it.
  - **Processed-event record:** `pk = PROCESSED#streak-processor#<eventId>` (R5).
  - **Processing one `ActivityLogged`:** a consistent `Query` of the habit's day items
    (`begins_with(sk, "DAY#<habitId>#")`) and a consistent `GetItem` of its streak item. Apply the
    change if it is newer (R7), recompute, then write the day item and the streak item in the
    transaction. The streak item's condition is `version = :read` (or `attribute_not_exists(pk)`
    for the first one) and its `version` goes up by 1. So two events for the same habit processed
    at once can't both win on a stale read (R5's retry).
  - **Reads:** Tracking queries `pk = USER#<sub>` with `begins_with(sk, "STREAK#")` for all
    streaks, or gets one streak item. The key is built from the token's `sub` only, so a caller
    can't address another member's partition (FR-021).
- **Rationale:** the system design lists exactly one table for Event Tracking. Putting the
  member's streaks and day statuses in one partition makes the reads one query, and the sort-key
  prefixes keep streak reads from touching day items. History grows by at most one small item per
  habit per day (clarification Q3), which a query reads in one page for years.
- **Alternatives considered:**
  - **Store only the last 8 days of statuses plus summarised older runs:** smaller, but the
    longest-streak rule then depends on a summary that a correction inside the window must split
    and merge correctly. That is more code and more tests for no visible benefit (rejected in
    clarification Q3).
  - **`pk = HABIT#<habitId>`:** processing would be one query, but listing a member's streaks
    would need a secondary index on the user.
  - **A separate table for processed records:** a second table per consumer, and the transaction
    would span two tables for no gain.

## R7. Streak rules and the shared example cases

- **Decision:** the rules are written once, in
  `backend/services/tracking/streak-rules/README.md`, with
  `backend/services/tracking/streak-rules/cases.json` holding the example cases. Both
  implementations are tested against every case (FR-015, system design section 3.1).
  - **Processor side (TypeScript, `streak-processor/src/streak-rules.ts`):**
    `computeStreak(days)` returns `currentStreak`, `longestStreak` and `latestDoneDate`.
    - A **run** is consecutive calendar days that are all `done`. A `missed` day or a day with no
      entry ends it.
    - **`longestStreak`** is the longest run.
    - **`currentStreak`** is the length of the run that ends on `latestDoneDate`, or **0 when a
      `missed` day is logged after `latestDoneDate`**. A member who marks today as missed has
      broken their streak, so the spec's US1 independent test expects 0. FR-013 is tightened to
      say so (the spec is updated with this plan).
  - **Read side (C#, `Domain/Streaks/StreakSnapshot.CurrentOn(today)`):** the stored
    `currentStreak` if `latestDoneDate` is on or after `today − 1`, otherwise 0 (lapse, FR-020).
    `longestStreak` is returned as stored.
  - **Case format:** each case has the `entries` (`date`, `status`), a `today`, the processor's
    expected `currentStreak`, `longestStreak` and `latestDoneDate`, and the read's expected
    `currentStreak` and `longestStreak` for that `today`. Every edge case in the spec has a case:
    a missed day, a gap, a late fill, a correction inside a run, today not logged yet, today
    missed, a lapse, no done days, and a missed first entry.
  - **Out-of-order changes to one day (FR-014):** a change replaces the stored day status only
    when its envelope `occurredAt` is later, or equal with a greater `eventId` (a total order,
    so every delivery order ends the same). An older change is **stale**: it is recorded as
    processed and changes nothing. The time of the change comes from the envelope, which already
    has `occurredAt` (the commit time of the entry change, from slice 4's outbox).
  - **`StreakUpdated`:** published when `currentStreak` or `longestStreak` differs from the
    stored values, or from 0 and 0 when there were none (FR-017). Its `currentStreak` is the
    processor's value, which includes breaks by missed days but not the time lapse. A lapse
    publishes nothing (spec edge case), and the read side applies it. The schema says so, so
    consumers in slices 6 to 8 don't mistake it for "current today".
- **Rationale:** the lapse depends on the member's today, which only a read has (clarification
  Q1). Everything else depends only on the entries, so the processor computes it once per change.
  Splitting the rule there keeps the TypeScript and C# halves small and both testable against one
  file.
- **Alternatives considered:**
  - **One implementation, called by the other:** a Node consumer can't call C# code, and Tracking
    calling the processor would put it back in the request path.
  - **Compute the whole streak on read from the day items:** reads would scan every day's history
    and the C# side would duplicate the run logic. It would also mean no `StreakUpdated` for
    consumers.
  - **Order by arrival:** wrong under at-least-once, unordered delivery (US2-3).

## R8. Streak reads in Event Tracking

- **Decision:** two operations in `contracts/openapi/tracking.yaml`, served by Tracking from the
  `tracking-streaks` table with no call to Habit (FR-019, FR-022):
  - `GET /api/tracking/habits/{habitId}/streak?today=YYYY-MM-DD` → `200 Streak`.
  - `GET /api/tracking/streaks?today=YYYY-MM-DD&page&pageSize` → `200 StreakPage`
    (`PagedResponse<T>`, D17). It lists the caller's habits that have streak data, ordered by
    `habitId`, with `pageSize` at most 100. A habit missing from the list has no streak yet.
  - **`Streak`:** `habitId`, `currentStreak` and `longestStreak`, nothing else. The response never
    carries an owner.
  - **`today`:** required, a real date within one day of the service's UTC date (clarification Q1,
    FR-020). Otherwise `400` with `errors.today`. It reuses the tolerance from slice 4's
    `LoggingWindow`.
  - **Privacy (FR-021):** a habit the caller doesn't own, or one that doesn't exist, gets
    `200 { habitId, currentStreak: 0, longestStreak: 0 }`, byte for byte the same as one of the
    caller's own habits with no streak data. That is possible only because the key comes from
    `sub`. There is no `403` or `404` on these operations, so nothing reveals whether a habit
    exists. Roles grant nothing.
  - **Store unavailable:** a timeout (`Streaks__TimeoutMs`, default 2000), a connection failure or
    a missing table gives `503` (`StreaksUnavailable`, `FailureKind.Unavailable`), logged as
    `streak_read_failed` (FR-022).
  - **Layout (D16):**
    - `Domain/Streaks/`: `StreakSnapshot` (the stored values and `CurrentOn`) and `StreakDay`
      (the validated `today`).
    - `Application/Streaks/Queries/`: `GetStreak` and `ListStreaks`, each a query and its handler.
    - `Application/Streaks/Models/`: `StreakModel`.
    - `Application/Abstractions/`: `IStreakQueries` and `StreakStoreUnavailableException`.
    - `Infrastructure/Streaks/`: `DynamoStreakQueries`, `StreaksOptions` and its validator.
    - `Api/Streaks/`: `StreakEndpoints`, with `Contracts/StreakResponse`.
    This is the first DynamoDB access in a .NET service. CLAUDE.md's "EF Core only" rule covers
    the relational databases, and its wording is extended to say so.
- **Rationale:** reads are cheap key lookups in the member's own partition, and Tracking's task
  role already has read access to the table (system design 9.2). Echoing zeros for unknown habits
  is the only answer that is the same for "not yours", "doesn't exist" and "no streak yet".
- **Alternatives considered:**
  - **Ask Habit whether the caller owns the habit, then `404`:** FR-022 forbids the call, and a
    `404` would distinguish "exists" from "doesn't exist" for the owner only, a difference that
    adds nothing.
  - **A list without paging:** breaks the list shape every other operation uses (D17).
  - **Streaks embedded in the Habit API's responses:** Habit would read Tracking's data
    (Principle II).

## R9. AWS endpoints and credentials, locally and in AWS

- **Decision:** the code never branches on "local".
  - **Node:** the AWS SDK for JavaScript v3 reads service-specific endpoints from
    `AWS_ENDPOINT_URL_DYNAMODB`, `AWS_ENDPOINT_URL_SQS` and `AWS_ENDPOINT_URL_EVENTBRIDGE`. Compose
    sets them on the dispatcher (DynamoDB Local, ElasticMQ, and the dispatcher itself at
    `http://127.0.0.1:8080`), together with `AWS_REGION` and non-secret placeholder keys
    `AWS_ACCESS_KEY_ID=local` and `AWS_SECRET_ACCESS_KEY=local`. In AWS none of these are set,
    and the function role signs the calls.
  - **ElasticMQ and the SQS JSON protocol:** recent `@aws-sdk/client-sqs` versions speak the SQS
    JSON protocol. ElasticMQ has supported it since 1.5, so 1.7.1 works. To confirm at
    implementation: the queue URL format ElasticMQ 1.7.1 returns
    (`http://elasticmq:9324/000000000000/streak-processor-dlq` with `node-address` set to
    `elasticmq`).
  - **.NET (Tracking):** `Streaks__ServiceUrl`, the same pattern as slice 4's
    `Events__ServiceUrl`. When it is set, the client uses that URL with fixed placeholder
    credentials (`BasicAWSCredentials("local", "local")`). When it is unset (AWS), the default
    chain (the task role) applies.
- **Rationale:** DynamoDB Local requires signed requests, but ignores the key with `-sharedDb`.
  Slice 4's anonymous credentials work against the dispatcher, which reads no signature, but not
  against DynamoDB Local. Placeholder keys are not secrets: they open nothing that isn't already
  open on the Compose network.
- **Alternatives considered:**
  - **An `isLocal` flag in code:** a code path AWS never runs (Principle V).
  - **Real-looking keys in `.env`:** they invite copying real keys there.

## R10. Creating the local table

- **Decision:** at startup, before it reports healthy, the dispatcher creates every table listed
  in `infra/local/dynamodb/tables.json` (in `CreateTable` input format) if it doesn't exist, and
  turns on TTL. The file holds `tracking-streaks` now, and slices 6 and 7 add their tables. The
  dispatcher `depends_on` DynamoDB Local and ElasticMQ being healthy, and retries table creation
  for up to 60 seconds.
- **Rationale:** locally the dispatcher stands in for the Lambda platform, so "deploying" the
  Lambdas' resources belongs to it. A declarative file mirrors what the CDK will create in slice 9
  and can be read there. Tracking reads before the table exists get the normal `503`.
- **Alternatives considered:**
  - **Tracking creates the table at startup, like migrations:** Tracking's AWS role only reads
    the table, so this would be a local-only write permission and code path in a service.
  - **A one-shot `aws dynamodb create-table` container:** another image (the AWS CLI is about
    400 MB) and the one-shot init-container problems slice 2 met (feature 001 research R7).

## R11. Telemetry for consumers and deliveries

- **Decision:**
  - **Lambda code** depends only on `@opentelemetry/api`. The shared module starts a
    `process <detail-type>` span (consumer kind) whose parent comes from the envelope's
    `traceparent`, and the outgoing envelope carries that span's context. With no SDK registered,
    as in AWS, the API is a no-op. The module then copies the incoming `traceparent` unchanged, so
    the trace ID still flows (FR-010), and every log entry carries `traceId` parsed from it (system
    design section 6: CloudWatch Logs Insights follows traces by ID).
  - **The dispatcher** registers a tracer provider (`sdk-trace` with async-hooks context) and a
    logger provider (`sdk-logs`) exporting over OTLP/HTTP to `otel-collector:4318`. Each delivery
    is a `deliver <detail-type>` span (producer kind, parent = the envelope's `traceparent`), so
    the request, the outbox publish, the delivery, the processor's span and the `StreakUpdated`
    publish form one trace in Jaeger (US4-1).
  - **Logs** from the dispatcher and from each hosted function go to stdout and to Loki. Each
    function's logs carry `service.name` = the function name, through a logger provider per
    function. This fixes slice 4's gap, where the dispatcher's logs didn't reach Loki.
  - **Signals (FR-030):** structured log events that CloudWatch metric filters and Loki queries
    can count: `event_delivered`, `event_delivery_failed` (with `attempt`),
    `event_retry_scheduled`, `event_dead_lettered`, `event_processed` (with `outcome`),
    `event_rejected` and `consumer_conflict_retry`. Dead-letter queue depth is SQS's own
    `ApproximateNumberOfMessagesVisible` in AWS (system design section 6's "Dead-letter queue not
    empty" alarm), and the `count` returned by `GET /_local/dead-letters` locally (R16).
- **Rationale:** the Lambda code stays free of exporter setup and runs unchanged in AWS, where
  Jaeger isn't deployed (D8). Only the local host pays for the SDK.
- **Alternatives considered:**
  - **The OpenTelemetry Lambda layer in AWS:** an extra layer and collector configuration that
    the case study doesn't ask for (D8 already rejected X-Ray and ADOT).
  - **Collector `filelog` reading Docker's container logs:** depends on the host's Docker data
    path, which differs between WSL, Docker Desktop and CI.

## R12. Lambda packages and the workspaces

- **Decision:**
  - **Workspaces:** the root `package.json` gains `backend/lambdas/shared` and
    `backend/lambdas/streak-processor` (system design section 10 planned this). They are ES
    modules in TypeScript run through Node's type stripping, with erasable syntax only, like the
    dispatcher.
  - **Imports:** a Lambda imports the shared module by package name (`@teampulse/lambda-shared`).
    npm links the workspace into `node_modules`, and Node resolves the link to its real path
    outside `node_modules`, where type stripping applies. This was checked on Node 26.13.1. It
    fails only with `--preserve-symlinks`, which nothing here uses.
  - **The dispatcher image** copies `backend/lambdas/` and installs the streak-processor
    workspace's dependencies (`npm ci --omit=dev --workspace …`). Its memory limit goes from 128 MB
    to 192 MB, for the AWS SDK clients and the OpenTelemetry SDK. The build context is already the
    repository root.
  - **AWS packaging is slice 9's:** CDK's `NodejsFunction` bundles each handler with esbuild,
    including the JSON schemas it imports.
- **Rationale:** one lockfile and one install for all Node code (D12), and no build step locally.
- **Alternatives considered:**
  - **Relative imports (`../../shared/src/index.ts`):** they work too, but hide the shared
    module's dependencies from its own `package.json`.
  - **A compile step to JavaScript:** a second build pipeline for code Node already runs.

## R13. The app

- **Decision:**
  - **Library:** a new `tp-streak` component (props `current`, `longest` and `state`: `ready`,
    `loading` or `unavailable`) renders "3-day streak · Best 5", "No streak yet" (both 0),
    "Checking streak…" or "Streak temporarily unavailable". The value sits in an
    `aria-live="polite"` region, so a screen reader hears the update. New tokens
    `--tp-color-streak-active` and `--tp-color-streak-muted` are covered by the contrast test.
    `tp-habit-card` gains a `streak` slot (FR-023, FR-026).
  - **Data:** `#lib/streaks.ts` provides `loadStreaks(today)`, which reads every page of
    `GET /api/tracking/streaks` into a `Map<habitId, Streak>`, and
    `watchStreak(habitId, previous, today, { intervalMs: 1000, timeoutMs: 10000, signal })`. The
    latter re-reads `GET …/habits/{habitId}/streak` until the values differ from `previous` or
    time runs out (clarification Q4, FR-024). A newer log of the same habit cancels the older
    watch through its `AbortSignal`.
  - **Pages:** the dashboard's Today cards, the habit list and the habit page show `tp-streak` in
    the card's slot. The habit page reads one streak, and the dashboard and list read all.
    `today` is `localToday()`. A `503` or network failure sets `state = unavailable` for the
    streak area only. The rest of the page renders normally (FR-025). Teammates' shared habits on
    `/habits/team` show no streak.
- **Rationale:** polling a cheap key read is enough for "visible within 5 s" (SC-001) and needs
  no push channel, which the static S3 build and the ALB don't provide. The app never computes a
  streak, so FR-015's two implementations stay two.
- **Alternatives considered:**
  - **Server-sent events or WebSockets:** a long-lived connection through CloudFront and the ALB,
    and a new endpoint type, for a few seconds of latency.
  - **Optimistic local computation:** a third implementation of the rules, and it would disagree
    with the server after any out-of-order correction.

## R14. Testing

- **Streak rules, both sides:** each side's unit tests run every case in `cases.json`. The
  processor side also runs property tests: random entry histories, delivered in 100 or more
  shuffled orders with repeats, must end at the result computed directly from the final entries
  (SC-002).
- **Shared consumer module (`node --test`):** envelope and schema rejection (→ dead-letter, no
  throw), repeat → no-op, unsent outgoing → republished with the same `eventId`, a
  `PutEvents` failure → throw, a conflict → re-run, and logs with no free text. Its tests use
  in-memory fakes of the three AWS clients (their `send` methods).
- **Streak processor integration (`node --test` + `testcontainers`):** DynamoDB Local 3.3.2 in a
  container, one table per test file. They cover:
  - US2's scenarios end to end through the handler.
  - SC-002 and SC-003 on the real store: every event delivered again → zero changes and zero
    extra `StreakUpdated`.
  - Concurrent deliveries for one habit → the right final streak.
  - A crash between the commit and `PutEvents`, simulated by a failing fake bus → the next
    delivery republishes with the same `eventId`.
  - Every published envelope checked against `envelope.schema.json` and
    `streak-updated.schema.json` (FR-027).
  - The written items checked against the item formats in the data model, sections 1 to 3.
- **Dispatcher (`node --test`):**
  - Routing loads the new rule.
  - An EventBridge-shaped event reaches a fake handler.
  - Retries happen at the configured delays (injected clock), then the dead-letter message has
    the original event and its attributes (fake SQS client).
  - A failing target doesn't delay another delivery or the `PutEvents` response.
  - Startup refuses a routing target with no registered handler.
  - `/_local/dead-letters` parses and dedupes peeked messages.
- **Tracking (.NET, xUnit v3):**
  - **Unit:** `StreakSnapshot.CurrentOn` against `cases.json`, and the `StreakDay` tolerance.
  - **Integration:** `WebApplicationFactory` with a `DynamoDbContainerFixture` (new in
    `BuildingBlocks.Testing`, one container per assembly and one table per class), seeded with
    items in the data model's format. The tests cover reads, `today` validation, paging, `503`
    with the store stopped, the privacy matrix (owner, other member, manager, administrator →
    identical zero response, SC-006, FR-028), endpoint enumeration, contract tests for both
    operations, and the log scan.
- **App:** Vitest for `loadStreaks` paging, `watchStreak` (stops on change, at 10 s and on
  abort), and the unavailable state on each page. `@stencil/vitest` for `tp-streak` and the card
  slot. The contrast test covers the new tokens.
- **Stack (smoke):**
  - **`streaks`** (also run by `all`) seeds two earlier days as `ActivityLogged` events on the
    bus, logs today through Tracking's API, and waits for a streak of 3 within 10 s. Slice 4's
    logging window doesn't allow earlier days on a new habit (spec Assumptions). It finds
    `StreakUpdated` in `/_local/events` under the logging request's `correlationId`, and checks
    the event against its schema. The late-fill and correction steps also use seeded days.
  - It then sends an invalid `ActivityLogged` straight to the dispatcher. It finds the event in
    `/_local/dead-letters` with its reason within 2 minutes, and checks that a valid event sent
    afterwards is still processed (SC-005).
  - It also scans Loki for the habit name and the token (SC-007).
  - **`streaks-load`** (named only, like `habits-load`) has 50 members log at once, and requires
    every `StreakUpdated` within 10 s of its `ActivityLogged` (SC-004).
  - Slice 2's `dispatcher` check changes its routed `ActivityLogged` sample to an unrouted type,
    so the smoke run leaves the dead-letter queue holding only `streaks`' deliberate event.

## R15. Local stack changes

- **`compose.yaml`:**
  - **`event-dispatcher`:**
    - The AWS endpoint, region and placeholder-key variables (R9).
    - `EVENT_BUS_NAME`, `STREAK_PROCESSOR_TABLE_NAME`, `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL`,
      and the `DELIVERY_*` and `INVOKE_TIMEOUT_MS` settings.
    - `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4318`.
    - `depends_on` DynamoDB Local and ElasticMQ being healthy, a 192 MB memory limit, and a
      healthcheck on `/health`, which now waits for the table bootstrap.
  - **`elasticmq`:** mounts `infra/local/elasticmq/elasticmq.conf`.
  - **`tracking`:** adds `Streaks__ServiceUrl: http://dynamodb-local:8000`. There is no
    `depends_on`: a missing store gives `503`.
- **`.env.example`:** documents the new optional settings.
- **README:** a streaks section, how to list the dead-letter queue, and the local limitations
  (pending retries and ElasticMQ messages don't survive restarts).
- **No new secrets:** the placeholder AWS keys aren't secrets (R9).

## R16. Listing the dead-letter queue

- **Decision:** the dispatcher gets a second local-only read endpoint,
  `GET /_local/dead-letters?function=streak-processor&limit=…`. It peeks at the function's queue
  (`ReceiveMessage` with `VisibilityTimeout: 0`, repeated until no new `MessageId` appears, at
  most 100 messages) and returns the `count` and one entry per message:
  - `messageId` and `sentAt`
  - `function`
  - `errorCode` and `errorMessage`
  - from the original event: `eventId`, `source`, `detailType` and `correlationId`
  - the original `event` itself
  Reading removes nothing (FR-006, US4-2).
  - **Operator access:** the same `docker compose exec -T event-dispatcher node -e "fetch(…)"`
    pattern as `/_local/events`, documented in the README. In AWS, the SQS console or
    `aws sqs receive-message` shows the same message, because the format is Lambda's (R3).
- **Rationale:** the smoke checks and the operator need a list without consuming the messages.
  The dispatcher already talks to ElasticMQ, and its local endpoints are the established place
  for inspection that AWS provides through its own tools.
- **Alternatives considered:**
  - **ElasticMQ's statistics UI on port 9325:** shows counts only, not the messages or reasons,
    and needs another published port.
  - **A smoke subcommand:** the smoke container is a test tool, not something an operator should
    have to run to look at a queue.

## R17. Implementation findings

Recorded while implementing (tasks T001, T054, T060, T065).

- **T001, pins:** `AWSSDK.DynamoDBv2` `4.0.110.3` and `AWSSDK.EventBridge` `4.0.101.12` both
  resolve `AWSSDK.Core` `4.0.103`. No direct pin is needed, and `dotnet build` passes under
  warnings-as-errors.
- **Node SDK endpoints (R9):** the AWS SDK for JavaScript v3 reads `AWS_ENDPOINT_URL_DYNAMODB`,
  `AWS_ENDPOINT_URL_SQS` and `AWS_ENDPOINT_URL_EVENTBRIDGE` as planned. The dispatcher's retry tests
  drive the real handler with no client options. The SQS client verifies `MD5OfMessageBody` on every
  `SendMessage`, so a stand-in SQS endpoint must return a real checksum. ElasticMQ does.
- **ElasticMQ queue URL (R9):** `http://elasticmq:9324/000000000000/streak-processor-dlq`, with
  `node-address` set to `elasticmq` in `elasticmq.conf`. It works for `SendMessage` and the
  dead-letter listing.
- **OpenTelemetry JS 3.x (R11):** `@opentelemetry/sdk-trace` replaces `sdk-trace-base` and
  `sdk-trace-node`. `TracerProvider` takes `spanProcessors`, processors take `{ exporter }`, and the
  logs API is in `@opentelemetry/api`. Each hosted function gets its own `service.name`: the consumer
  module names its tracer after the function, and the dispatcher keeps one provider per name.
- **Logs in Loki (R11):** OTLP attributes such as `correlationId`, `eventName` and `outcome` become
  structured metadata. Queries filter with `| correlationId="…"`. Searching the line (`|= "…"`) only
  matches the message text. The quickstart and the smoke check use the filter form.
- **Concurrency (R5):** twenty simultaneous deliveries for one habit can exhaust a delivery's 3
  in-handler attempts. The handler then rejects, and the platform's redelivery succeeds. The
  integration test models that with redeliveries and ends at the right streak.
- **Tracking's first DynamoDB call (R8):** in a fresh 192 MB container, the SDK's first call
  (endpoint resolution, signing, connection) took longer than the 2 s read timeout, so the first
  streak read answered `503`. `StreakStoreWarmup` makes one throwaway read in the background at
  startup, never blocking startup or health. Compose also sets `Streaks__TimeoutMs=5000`, because
  DynamoDB Local (a JVM) can pause under load. The AWS default stays 2000.
- **T054, restart behaviour (US3-6):** checked by hand on 2026-11-30.
  - After `docker compose restart event-dispatcher`, the dispatcher reloaded its 1 routing rule and
    found `tracking-streaks` already there.
  - An `ActivityLogged` processed before the restart, re-sent with the same `eventId`, was logged as
    `event_processed` with `outcome: duplicate` and `published: 0`. No new `StreakUpdated` appeared
    under its correlation ID.
- **The local stack path:** CLAUDE.md pointed at `/mnt/c/Playground/NAGP/case-study-1`, which no
  longer holds the repository. Compose now runs from the repository folder, and CLAUDE.md says so.
- **Concurrency cap in the dispatcher:** the first `streaks-load` runs set off a retry storm.
  - **What happened:** 50 handlers started at once against DynamoDB Local, which serialises writes
    (file-backed SQLite with one writer), while 50 clients polled streaks. Attempts passed the 10 s
    invocation timeout.
  - **Why it grew:** a timed-out handler can't be stopped in-process (Lambda would kill it), so each
    retry added load on top of the abandoned attempt.
  - **The fix:** the dispatcher now runs at most `MAX_CONCURRENT_INVOCATIONS` (default 10) handlers
    at once, like a Lambda function's reserved concurrency. A delivery beyond that waits for a slot,
    and its timeout starts only when it runs.
  - **The poller:** the load check now polls once a second, as the app does. Polling every 250 ms
    measured the poller, not the pipeline.
- **T060, one trace (US4-1):** checked through Jaeger 2's `/api/v3` on 2026-11-30. One trace holds:
  - `gateway /api/tracking/`
  - Tracking's `PUT …/entries/{activityDate}`
  - the Habit lookup (`GET /api/habits/{habitId}`)
  - `deliver ActivityLogged` (event-dispatcher, parent: the `PUT`)
  - `process ActivityLogged` (streak-processor)

  The outbox publish is not a parent of the delivery. The envelope carries the request's
  `traceparent`, so the delivery hangs off the `PUT`. There is no separate span for publishing
  `StreakUpdated`; its envelope carries the processing span's context, so future consumers join the
  same trace.
- **A problem from before this slice: Jaeger in Grafana.** Jaeger 2.23 serves its query API under
  `/api/v3`. The legacy `/api/services` and `/api/traces` that Grafana's Jaeger data source calls
  answer `404`, so Grafana's Jaeger data source fails its health check. Traces reach Jaeger. Grafana
  can't show them until the data source is fixed (slice 2's provisioning), outside this slice.
- **A problem from before this slice: concurrent habit creation.** With 10 members creating habits
  at once, Habit sometimes answers `500` on a Postgres serialization failure (`40001`) that its
  serializable unit doesn't absorb. Slice 4's `habits-load` hits it during setup too. `streaks-load`
  now creates its habits one at a time.
- **T065, the checks on 2026-11-30:**
  - `dotnet build`: clean.
  - `dotnet test` (without the Timing trait): 648 of 648 pass, after the fix to `StreakStoreWarmup`
    described below.
  - `npm run build` and `npm run lint`: clean.
  - `npm test`: 77 (library), 159 (app), 21 (shared module), 39 (streak processor) and 84
    (dispatcher), all passing.
  - `docker compose run --rm smoke` (`all`): 66 of 66 steps pass.
  - **Not met here: `streaks-load` (SC-001, SC-004).** With all 50 members at once, it could not be
    shown to pass on this machine at the end of the day.
  - **What was measured:** after a day of test runs, DynamoDB Local's table had grown and single
    writes were about 3 times slower (a 3-put transaction went from 25 ms to 63 ms, and 10 concurrent
    ones took 1.3 s). Slice 4's own `habits-load` failed at the same time, with Tracking → Habit
    lookups timing out and a load average of 9 to 10 on 12 CPUs.
  - **What did pass:** on a fresh table, earlier the same day, 50 events published at once to the
    dispatcher produced all 50 `StreakUpdated` within 3.5 s (p95 3.3 s).
  - **To re-run:** use `streaks-load` on a freshly reset stack (`docker compose down -v`), as the
    quickstart's section 9 does.
- **`StreakStoreWarmup` and startup validation:** the first version took the DynamoDB client in its
  constructor. When the settings were invalid, that made the host fail while resolving its hosted
  services, and the host's `StopAsync` then threw on a null list instead of failing cleanly. The
  conformance test `Missing_public_key_fails_startup` caught it. The warm-up now resolves the client
  only inside its background read.
- **T066, a fresh installation (2026-12-01):** after `docker compose down -v`,
  `docker compose up -d --build --wait` was healthy in about 5 minutes, including Grafana's
  first-start migrations. `docker compose run --rm smoke` passed 66 of 66 steps.
- **`streaks-load` on the fresh stack: still failing. This corrects the T065 note above, which put
  it down to table growth.** Measured from inside the dispatcher against a fresh `tracking-streaks`:
  - **Reads:** DynamoDB Local serves 34 `GetItem`s a second one at a time, and about 120 a second
    at 50 at once.
  - **Writes:** 8 two-item `TransactWriteItems` a second one at a time (p50 155 ms), and 16 a
    second at 10 at once.
  - **What one event costs:** two writes, the transaction plus marking the processed-event record
    sent (D21). So 50 simultaneous events need at least 6 to 12 s of writes, before any reads.
  - **What the check adds:** its 50 clients each read their streak once a second, which competes
    for the same store.
  - **The result:** 18 handler attempts passed the 10 s timeout and 31 of Tracking's reads passed
    the 5 s timeout, so SC-001 and SC-004 aren't met with 50 members at once on the local platform.

  This is DynamoDB Local's own ceiling (file-backed SQLite with one writer, on the WSL disk), not a
  limit of the design. DynamoDB on-demand in AWS has no such ceiling. Single-member latency is
  within the targets: the `streaks` smoke check sees the streak within its 10 s wait every time.
- **Local load targets scaled (decided 2026-12-01):** SC-001 and SC-004 are measured locally with 10
  members at once, which fits DynamoDB Local's write throughput. The 50-member figure stays the
  target for AWS (slice 9). `streaks-load` reads `STREAKS_LOAD_MEMBERS` (default 10). On the fresh
  stack it passed: streak visible at p50 3.1 s and p95 3.3 s, and the slowest `StreakUpdated` reached
  the bus 2.2 s after its `ActivityLogged`.
