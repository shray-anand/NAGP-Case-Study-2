# Research: Notifications and Reminders

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

The rule from slice 2 still applies: a pin must be a stable release at least two weeks old.

## R1. New pins

- **Decision:** two NuGet packages, both on the `AWSSDK.Core` 4.0.103 line that
  `AWSSDK.EventBridge` and `AWSSDK.DynamoDBv2` already use (slice 5's rule: stay on 4.0):
  - **`AWSSDK.SQS` 4.0.100.26** (published 2026-11-10): the worker's queue client, and the
    ElasticMQ fixture in `TeamPulse.BuildingBlocks.Testing`.
  - **`AWSSDK.CloudWatchLogs` 4.0.108.2** (published 2026-11-10): the notification sink in AWS
    (R9).
  - **`Testcontainers` 4.16.0** is referenced directly by `TeamPulse.BuildingBlocks.Testing` for the
    generic ElasticMQ container. It already comes in transitively at that version through
    `Testcontainers.PostgreSql`; the direct reference only makes the dependency explicit.

  Node needs nothing new: the dispatcher already has `@aws-sdk/client-sqs` 3.1169.0 for dead
  letters.
- **Rationale:** both packages depend on `AWSSDK.Core [4.0.103, 5.0.0)`, so no second Core
  version enters the solution. Both are 24 days old today.
- **Alternatives considered:**
  - **The 4.1 SDK line:** needs Core 4.1, which would move EventBridge and DynamoDB too.
  - **A JSON Schema library for .NET** (for example JsonSchema.Net): see R4.

## R2. The worker's shape (D16: event handlers, no domain layer)

- **Decision:** one project, `backend/services/notification/TeamPulse.Notification.Worker`, root
  namespace `TeamPulse.Notification`, still hosted with `AddTeamPulseDefaults` and no path prefix,
  so it keeps `/health`, JSON logs, OTLP export and no public API. Its folders:

  | Folder | Holds |
  |---|---|
  | `Messaging/` | Queue options and client, the polling `QueueConsumer` (a `BackgroundService`), the message dispatcher (by `source` and `detail-type`), dead-lettering, the visibility heartbeat |
  | `Events/` | The envelope reader and one strict reader per consumed event (R4) |
  | `Handlers/` | One handler per event: `HabitCreated`, `HabitClosed` (`HabitArchived` and `HabitCompleted`), `ActivityLogged`, `StreakUpdated`, `BadgeAwarded`, `ChallengeJoined`, `ChallengeProgressUpdated`, `ReminderDue` |
  | `Rules/` | Pure functions with no I/O: `Milestones` (streak and team thresholds, highest reached) and `ReminderPlan` (open habits per member). The unit-test gate for the slice's rules |
  | `Store/` | The DynamoDB access for each item kind (R5), behind small classes the handlers take |
  | `Delivery/` | The notification entry, its identity, the claim protocol (R7) and the two sinks (R9) |

  C# conventions from CLAUDE.md apply (documentation, regions, one type per file, constructor
  injection). The "Service layout" section there describes the four domain-model services; this
  plan adds the Notification layout to it.
- **Rationale:** the system design classifies Notification as event handlers with no invariants to
  protect (D16). The only rules (thresholds, what counts as open) are pure functions, testable
  without a host, which gives the quality gate the constitution asks for.
- **Alternatives considered:**
  - **A Node Lambda instead of an ECS worker:** the system design fixes Notification as an ECS
    service consuming SQS, and the constitution requires .NET for the six services.
  - **The domain-model layout:** aggregates with nothing to protect (D16 rejected it).

## R3. Consuming the queue

- **Decision:**
  - **Polling:** `ReceiveMessage` with long polling (20 s), up to 10 messages per call, all
    attributes (`ApproximateReceiveCount`). Up to `Queue__MaxConcurrency` (default 10) messages are
    processed at once; the loop doesn't receive more than it has free slots for.
  - **Success:** the handler returns, then `DeleteMessage`.
  - **Never-retry failure** (R4: bad envelope, bad `data`, unsupported schema version, unknown
    event): the worker sends the message to the notification dead-letter queue itself, in the same
    format as D22 (body unchanged, attributes `RequestID`, `ErrorCode: InvalidEvent`,
    `ErrorMessage`), logs `event_rejected`, then deletes it. If the send fails, the message stays
    and is retried.
  - **Retryable failure** (store unavailable, sink failure, a live claim held elsewhere, any
    unexpected exception): the message is not deleted. The worker sets its visibility to
    `min(2 s × 2^(receiveCount − 1), 60 s)`, so retries come at about 2, 4, 8 and 16 s instead of
    after the full timeout, and logs `event_processing_failed`.
  - **Redrive:** the queue's redrive policy moves a message to the dead-letter queue after 5
    receives (`maxReceiveCount = 5`). A message moved by redrive keeps its body but has no
    `ErrorCode` attribute; the listing shows `null` for it.
  - **Visibility timeout:** 60 s on the queue. While a handler runs longer than 20 s (a reminder run
    over many members), a heartbeat extends the message's visibility by 60 s every 20 s, so another
    poller never receives it while it is still in progress.
  - **Shutdown:** the loop stops receiving; in-flight handlers finish within the host's shutdown
    timeout. Unfinished messages simply reappear (R7 makes that harmless).
- **Rationale:** standard SQS consumer behaviour, with the dead-letter format consumers already use
  so one listing reads both. Shortening the visibility on failure keeps a brief store outage from
  delaying notifications by minutes, while the redrive bound (5 receives, about 30 s in all with
  the backoff) still moves poison messages aside (SC-006).
- **Alternatives considered:**
  - **Let invalid messages run out their receives:** five pointless attempts and a minute's delay,
    and no `ErrorCode` saying why (D22 rejected the same for Lambdas).
  - **A FIFO queue:** EventBridge can target one, but ordering per group doesn't remove the need for
    order-independent handlers (events from different publishers interleave anyway), and FIFO
    throughput and deduplication windows add limits for nothing.

## R4. Checking messages in .NET

- **Decision:** each message is checked in three steps, and any failure is a never-retry failure:
  1. **The EventBridge shape:** a JSON object with `source`, `detail-type` and an object `detail`.
  2. **The envelope** (`envelope.schema.json`): every required member with its type and format
     (`eventId` a UUID, `schemaVersion` an integer, `occurredAt` a date-time, `correlationId`
     matching its pattern, `traceparent` when present), no unknown members.
  3. **`data`:** a strict reader per event, `Events/<Event>Data.Read(JsonElement)`, that mirrors its
     schema exactly: every required property, its type, format, enum, pattern and range, and
     `additionalProperties: false`. The accepted triples are the nine `(source, detail-type,
     schemaVersion 1)` pairs.

  The readers are hand-written, and a **schema-derived contract test** keeps them honest: for each
  schema in `contracts/events/` that the worker consumes, the test builds a valid sample from the
  schema and checks it is accepted, then derives invalid samples (each required property removed,
  an unknown property added, each enum, pattern, format and bound violated) and checks each is
  rejected. A new property in a schema fails the test until the reader learns it.
- **Rationale:** the service images build with `backend/` as their context (system design section
  10), so `contracts/events/*.schema.json` isn't available to the worker at build time, and a copy
  would be a second source of truth. The schemas use a small keyword set (the smoke check's
  `event-schema.ts` covers it in a page), and the derived tests check the reader against the real
  files on every test run.
- **Alternatives considered:**
  - **JsonSchema.Net with the schemas embedded:** needs the repository root as the build context,
    or Compose `additional_contexts` plus the same in the CDK's image assets in slice 9. A new
    production dependency and a build change for nine small schemas.
  - **A tolerant reader** (only the fields read, extra members ignored): simpler, but FR-007 asks
    for the schema check, and the Node consumers apply the full schemas.

## R5. The store: one table, `notification-reminders` (new decision D26)

- **Decision:** all of Notification's state is in one DynamoDB table, `notification-reminders`, keys
  `pk` and `sk`, TTL attribute `expiresAt`, with five item kinds ([data model](data-model.md)
  sections 1 to 5):

  | Item | Key | Written by |
  |---|---|---|
  | Habit record | `HABITS` / `HABIT#<userId>#<habitId>` | `HabitCreated`, `HabitArchived`, `HabitCompleted` |
  | Logged day | `LOGGED#<date>` / `HABIT#<habitId>` | `ActivityLogged` |
  | Challenge participant | `PARTICIPANTS#<challengeId>#<teamId>` / `USER#<userId>` | `ChallengeJoined` |
  | Delivery claim | `DELIVERY#<notificationId>` / `DELIVERY` | every exact notification (R7) |
  | Milestone record | `MILESTONE#streak#<habitId>` or `MILESTONE#team#<challengeId>#<teamId>` / `MILESTONE` | streak and team milestones (R8) |

  All habit records share one partition, so a reminder run reads them with one paged `Query`. Logged
  days are partitioned by date, so a run reads its day with one `Query`. The table name stays the
  one section 3 gives; D26 records that it holds more than reminders, as D23 did for Challenge.
- **Rationale:** the task role in section 9.2 already grants one table. The items are small, the
  partitions are bounded by the platform's size (hundreds of members), and every write is a single
  item, so there is no cross-table transaction to coordinate.
- **Alternatives considered:**
  - **A table per item kind:** five bootstraps, five IAM grants and five shares of the free tier's
    capacity for data one worker reads and writes.
  - **Sharding the `HABITS` partition:** a single partition serves 3,000 reads and 1,000 writes a
    second, far beyond hundreds of habits created a day. It can be split by a hash prefix if that
    ever changes.
  - **A Scan for the reminder run:** reads every claim and day item too.

## R6. The reminder projection and the run

- **Decision:**
  - **Habit records** are written with single `UpdateItem` calls that commute, so any order of the
    three habit events ends in the same state:
    - `HabitCreated`: `SET userId, habitId, activityType, createdOn, status = if_not_exists(status,
      active)`. `createdOn` is the UTC date of the envelope's `occurredAt`.
    - `HabitArchived` and `HabitCompleted`: `SET userId, habitId, activityType, status = inactive,
      expiresAt = now + 30 days`. An inactive record is a tombstone: a `HabitCreated` arriving after
      it can't make it active again. It expires after 30 days, long after the queue's 4-day
      retention makes a late `HabitCreated` impossible.
  - **Logged days:** `ActivityLogged` puts `LOGGED#<activityDate>` / `HABIT#<habitId>` with
    `userId` and `expiresAt = activityDate + 8 days`. Done and missed are the same: the day has an
    entry. It doesn't need the habit record, so a log that arrives first still counts (spec US1
    scenario 5).
  - **The run** (`ReminderDue`): the day is the UTC date of `data.scheduledAt` (R10).
    1. If the day is more than 7 days before the worker's UTC today, the run is stale: it delivers
       nothing and logs `event_processed` with outcome `stale`. Logged days and reminder claims live
       longer than that (8 and 10 days), so a run inside the window always sees them.
    2. `Query HABITS` (paged), keep records with `status = active` and `createdOn <= day`.
    3. `Query LOGGED#<day>` for the habits that have an entry.
    4. `ReminderPlan` groups the open habits by member, sorted by habit identifier.
    5. Each member's reminder goes through the claim protocol (R7) with identity
       `reminder:<userId>:<day>`, at most 8 members at once. The run's message heartbeat (R3) keeps
       it invisible while it works.
    6. `reminder_run_completed` logs the day, the number of members reminded, already reminded, and
       the duration, never anyone's identity.
  - **Future days** are allowed: only the local trigger can produce them (R12), and the smoke
    checks use them so a real evening run can't interfere.
- **Rationale:** commuting single-item writes make the projection order-independent without locks
  or versions. Two queries per run are enough for the platform's size, and per-member claims make a
  run that fails half-way safe to retry.
- **Alternatives considered:**
  - **Logged days as a set on the habit record:** one item fewer, but a log arriving before the
    creation would need the same stub, and pruning old dates needs a read-modify-write.
  - **Deleting habit records on archive:** a `HabitCreated` delivered late would bring the habit
    back.
  - **One message per member** (the run fanning out through the queue): more moving parts and an
    internal message type, for a run that takes seconds.

## R7. Exactly one entry per notification: identities and claims (new decision D29)

- **Decision:** every notification has an identity, its `notificationId`:

  | Kind | `notificationId` |
  |---|---|
  | `reminder` | `reminder:<userId>:<date>` |
  | `badge-awarded` | `badge-awarded:<userId>:<badgeId>` |
  | `challenge-joined` | `challenge-joined:<userId>:<challengeId>` |
  | `streak-milestone` | `streak-milestone:<habitId>:<milestone>` |
  | `team-milestone` | `team-milestone:<userId>:<challengeId>:<milestone>` |

  For the three exact kinds, the worker runs a **claim protocol** on the delivery claim item:
  1. **Claim:** `UpdateItem SET state = pending, claimToken = <new UUID>, leaseUntil = now + 30 s`
     with condition `attribute_not_exists(pk) OR (state = pending AND (leaseUntil < :now OR
     claimToken = :token))`, and `ReturnValuesOnConditionCheckFailure = ALL_OLD`. A claim write the
     store doesn't answer in time may still have landed, so it is retried (three attempts in all)
     with the same token: the `claimToken = :token` branch lets the retry find its own claim instead
     of being held out by its own lease. The token is a fresh UUID per claim, so no other copy can
     match it.
     - **Condition failed, `state = delivered`:** a duplicate. Nothing more; outcome `duplicate`.
     - **Condition failed, `state = pending` with a live lease:** another copy is delivering it
       now. A retryable failure: if that copy fails, this message comes back after the lease and
       delivers it.
  2. **Write** the entry to the sink (R9). On failure, release the claim (`DeleteItem` with
     condition `claimToken = :token`, best effort) and fail retryably.
  3. **Confirm:** `UpdateItem SET state = delivered, deliveredAt REMOVE leaseUntil, claimToken`
     with condition `claimToken = :token`, retried like the claim; a retry that finds the claim
     delivered with no token left counts as confirmed (the earlier attempt landed). If the condition
     fails (the lease ran out and another copy reclaimed it), log `delivery_claim_lost`: that copy
     may write a second entry. This, and a crash
     between steps 2 and 3, are the only ways a duplicate appears; nothing is ever lost (FR-009).

  The lease (30 s) is shorter than the queue's visibility timeout (60 s), so a message abandoned by
  a crashed worker reappears only after its claim has expired. Reminder claims expire 10 days after
  their day (`expiresAt`); the others are kept, because a badge, a join and a milestone are once
  ever.

  The worker keeps **no `eventId` record**. Every handler is idempotent through its notification
  identities and its commuting projection writes, which also covers two *different* events that
  cause the same notification (the processors republish with the same `eventId`, but a second run
  for the same day has a new one).
- **Rationale:** a log entry can't share a transaction with DynamoDB, so the choice is between "at
  most once" and "at least once". The spec chose at least once with no duplicates under
  redelivery. The claim makes concurrent copies (an SQS duplicate, a repeated run) wait instead of
  both writing, and the lease makes a crashed copy's claim recoverable.
- **Alternatives considered:**
  - **Record after writing, conditionally:** one write instead of two, but two concurrent copies
    both write their entry before either records it, which a repeated run makes likely.
  - **Record before writing:** a crash in between loses the notification.
  - **The shared consumer module's `eventId` marker (D21):** Node only, and it deduplicates events,
    not notifications; a repeated run has a new `eventId` and would remind everyone again.

## R8. Milestones and the minimum group size

- **Decision:**
  - **Thresholds** (in `Rules/Milestones`, documented with the worker): streaks 3, 7, 14, 30, 60,
    100 days on `currentStreak`; teams 25, 50, 75, 100 percent on `percentComplete`. The rule returns
    the highest threshold at or below the value, or none.
  - **Milestone record** (one per habit, one per team in a challenge) holds `highest`, the highest
    milestone announced or being announced, plus `pending`, `claimToken` and `leaseUntil` while a
    delivery is in progress. Claiming milestone `m`: `SET highest = :m, pending = :m, claimToken,
    leaseUntil` with condition `attribute_not_exists(highest) OR highest < :m OR (pending = :m AND
    (leaseUntil < :now OR claimToken = :token))`, the token branch for this claim's own write retried
    after a timeout, as in R7. Every milestone at or below `highest` counts as announced, so a jump
    announces only the highest one and the skipped ones never come later (spec US2 scenario 2, US3
    scenario 4). A condition failure with `pending = :m` and a live lease is retryable, as in R7;
    otherwise the event is a duplicate or stale. Confirming removes `pending`, `claimToken` and
    `leaseUntil` with condition `claimToken = :token`. A higher milestone claimed while a lower one
    is pending replaces it; the higher one is the one that matters.
  - **Streak milestones** go to the habit's owner, with the habit's activity type read from its
    habit record when the record exists (it is omitted otherwise).
  - **Team milestones:** when `participants < 3` the handler returns at once: nothing is read,
    written or delivered (FR-019), so a team that later reaches 3 announces only its highest
    milestone then. Otherwise, after the claim, it queries `PARTICIPANTS#<challengeId>#<teamId>`
    and writes one entry per participant, then confirms. A crash part-way through the fan-out means
    the message comes back after the lease and writes every participant's entry again: the accepted
    duplicate case.
  - **Participants** are put by `ChallengeJoined` with `expiresAt = endDate + 30 days`, which
    outlives the last standing changes (slice 6 accepts late logging until `endDate + 9`).
  - The number of participants is the event's `participants`, the Challenge service's own count,
    not the number of participant items the worker happens to have.
- **Rationale:** one record per habit or team makes "announced once, highest only" a single
  conditional write, independent of order. Checking the group size before anything else means no
  state about a small team exists at all.
- **Alternatives considered:**
  - **A claim item per milestone:** a jump would need a transaction over several claims.
  - **Announcing every standing change:** rejected in the spec (Assumptions).
  - **Counting participant items for the threshold:** the worker's copy can trail a join, so it
    could under-count; the event's own count is authoritative.

## R9. Delivering entries: a dedicated stream, locally and in AWS (new decision D27)

- **Decision:** the worker writes every notification through `INotificationSink`, chosen by
  `NotificationLog__Target`:
  - **`otlp` (local):** a second OpenTelemetry logger provider, separate from the host's, with its
    own resource: `service.name = notification` and `teampulse.log_stream = notifications`. It
    exports over OTLP to the same collector, and Loki's OTLP settings index
    `teampulse.log_stream` as the label `teampulse_log_stream`. Each entry is one log record:
    the body is the entry's JSON, and `notificationId`, `kind`, `userId` and `correlationId` are
    attributes (structured metadata in Loki). After each record the sink calls `ForceFlush` with
    `NotificationLog__FlushTimeoutMs` (default 5,000); a failed flush is a sink failure (R7, step 2).
    The host's provider never sees these records, so they appear only under the label.
  - **`cloudwatch` (AWS):** `PutLogEvents` to the log group `NotificationLog__LogGroupName`
    (`/teampulse/notifications`, created by the CDK with 7-day retention), on a log stream the
    worker creates at startup (`notification/<task or host id>/<start time>`). The message is the
    same JSON. No sequence tokens are needed.
  - **Entry format:** `contracts/notifications/notification-entry.schema.json` (Phase 1). Kinds,
    opaque identifiers, dates, numbers, activity types and the causing event's `eventId`,
    `correlationId` and `traceId`. Never names, descriptions, emails or tokens.
  - **Readable by operators only:** no service exposes the entries, and no task role can read logs.
    In AWS the dedicated group lets slice 9 grant read on it to the operator role alone; locally the
    entries are in Grafana, which is bound to 127.0.0.1 like the rest of the observability stack.
  - **Fallback if Loki won't index the resource attribute:** set `service.name =
    notification-delivery` on the sink's resource instead, which Loki indexes by default. The
    tasks verify the label first.
- **Rationale:** an ECS container has one log driver, so stdout can't feed two log groups without a
  FireLens sidecar. Writing to the dedicated group directly keeps the worker's operational logs on
  stdout as every service's, and makes the separation explicit in code. Locally, a second provider
  with its own resource is the only way to give the entries their own index label without
  collector rules. Flushing per entry makes "written" mean "accepted by the pipeline" in both
  sinks, which the claim protocol relies on.
- **Alternatives considered:**
  - **FireLens with Fluent Bit routing by a field:** an extra container per task and a second log
    configuration language, for one stream.
  - **One stream for everything, filtered at query time:** fails "dedicated log group or label"
    (constitution Principle I) and access couldn't be restricted.
  - **CloudWatch's OTLP endpoint:** needs SigV4 signing the .NET OTLP exporter doesn't do.
  - **A collector processor lifting a log attribute to a resource (`groupbyattrs`):** works only
    locally, so the two sides would differ more.

## R10. `ReminderDue`: the schedule and its message (new decision D28)

- **Decision:**
  - **Definition:** a new contract file, `contracts/events/schedules.json` (with
    `schedules.schema.json`), read by the local dispatcher and the CDK, like `routing.json`. One
    entry: `reminder-due-daily`, expression `cron(0 17 * * ? *)` (17:00 UTC daily), source
    `teampulse.scheduler`, detail-type `ReminderDue`, schema version 1, target the `notification`
    queue. The schema allows only daily expressions, `cron(<minute> <hour> * * ? *)`, which is all
    this slice needs and keeps the local stand-in trivial.
  - **The time is configuration:** the dispatcher takes `SCHEDULE_<NAME>_EXPRESSION`
    (`SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION`) to override it locally, and the CDK will take a context
    value in slice 9 (FR-002).
  - **In AWS:** an EventBridge scheduled rule on the **default** bus (scheduled rules can't live on a
    custom bus) whose only target is the notification queue, with an input transformer that writes
    the message in exactly the shape every other event reaches the queue in:

    ```json
    {
      "version": "0", "id": <$.id>, "detail-type": "ReminderDue", "source": "teampulse.scheduler",
      "account": <$.account>, "time": <$.time>, "region": <$.region>, "resources": [],
      "detail": { "eventId": <$.id>, "schemaVersion": 1, "occurredAt": <$.time>,
                  "correlationId": <$.id>, "data": { "scheduledAt": <$.time> } }
    }
    ```

    `$.id` is the scheduled event's UUID, which satisfies the envelope's `eventId` format and the
    correlation ID pattern.
  - **`data.scheduledAt`, not `date`:** neither an input transformer nor EventBridge Scheduler can
    format a date, only copy the time. The worker takes the run's day as the UTC date of
    `scheduledAt`. The system design's catalog changes from `date` to `scheduledAt`.
  - **Schema:** `contracts/events/reminder-due.schema.json`, `x-source: teampulse.scheduler`.
- **Rationale:** the message reaches the worker in one shape whatever produced it, so the worker
  has a single reader and Principle V holds. A transformer on a classic scheduled rule produces a
  UUID; EventBridge Scheduler's context attributes don't.
- **Alternatives considered:**
  - **EventBridge Scheduler putting the event on the `teampulse` bus**, routed by an ordinary rule:
    neat locally, but its `execution-id` isn't a UUID, so the envelope check would fail.
  - **The worker running its own timer:** not the "scheduled rule" the system design names, and two
    tasks after scaling would both fire (harmless with R7, but noisy).
  - **Accepting AWS's raw `Scheduled Event`:** a second message shape for one event, with no
    envelope.
  - **Putting the schedule into `routing.json`:** `routing.json` describes rules on the `teampulse`
    bus, and a separate file keeps the parallel slice 7 from conflicting in `routing.schema.json`.

## R11. Routing

- **Decision:** `routing.json` gains eight rules, one per event, each with one target
  `{ "type": "sqs", "queue": "notification" }`: `habit-created-to-notification`,
  `habit-archived-to-notification`, `habit-completed-to-notification`,
  `activity-logged-to-notification`, `streak-updated-to-notification`,
  `challenge-joined-to-notification`, `challenge-progress-updated-to-notification` and
  `badge-awarded-to-notification`. `routing.schema.json` already allows the target. Existing rules
  are unchanged (FR-001).
  - **When they land:** with the dispatcher task that forwards to queues (R12). Before that, the
    dispatcher ignores queue targets, so the rules would be silently undelivered.
  - **The `dispatcher` smoke check:** its sample sends `HabitCreated` and `HabitArchived` with
    placeholder `data`. Both are now routed, and the worker would dead-letter them on every smoke
    run. The sample changes to source `teampulse.smoke`, detail-type `SmokeProbe`, which no rule
    matches.
- **Rationale:** one rule per event and target is the existing pattern (slice 6 research R11), and
  it keeps slice 7's added rules in separate entries.
- **Alternatives considered:** adding the queue as a second target of existing rules: changes rules
  slice 5 and 6 own, and would conflict with slice 7 for no gain.

## R12. Dispatcher changes, kept self-contained

- **Decision:** queue forwarding and the schedule are new modules beside the function delivery;
  `functions.ts` and `delivery.ts`, which slice 7 changes, are untouched.
  - **`put-events.ts`:** an accepted entry also lists its matched queue targets
    (`AcceptedEntry.queues`), and is returned when it matched a function or a queue.
  - **`queues.ts` (new):** `queueTargets(router)`, `checkQueueTargets()` (every queue target needs
    `<QUEUE>_QUEUE_URL`; startup fails otherwise), and the `QueueForwarder`: one `SendMessage` per
    queue per entry, body = the same EventBridge-shaped event the Lambda targets get
    (`toLambdaEvent`), after `PutEvents` has been answered. Failures are retried with the delivery
    settings (2 retries, 2 s base) and then logged as `event_forward_failed`. Logs:
    `event_forwarded`, `event_forward_failed`.
  - **`schedules.ts` (new):** reads `schedules.json` (`SCHEDULES_FILE`), applies overrides, and arms
    one timer per schedule for its next UTC fire time; on firing, sends the R10 message to the
    target queue with a new UUID as `eventId` and `correlationId`, and logs `schedule_fired`.
    `SCHEDULES_ENABLED=false` turns the timers off (tests, demos).
  - **`POST /_local/schedules/{name}/run?date=YYYY-MM-DD[&correlationId=…]` (new, local only):**
    sends the schedule's message now, with `scheduledAt` = that date at the schedule's time. Answers
    `202` with `eventId`, `correlationId` and `scheduledAt`. This is the "trigger a run for a chosen
    day" of FR-025.
  - **`GET /_local/dead-letters`:** accepts `queue=notification` as well as `function=…`, reading
    `NOTIFICATION_DEAD_LETTER_QUEUE_URL`. Exactly one of the two parameters.
  - **`server.ts`:** wires the forwarder, the schedules and the new route. The only shared file both
    slices touch besides `routing.json`.
- **Rationale:** slice 7 only adds a function (`functions.ts`), its table and its rules. Keeping
  queue code in new files limits the merge to `routing.json` and a few lines of `server.ts` and
  `compose.yaml`.
- **Alternatives considered:**
  - **Generalising `Deliverer` to any target type:** cleaner in the end, but rewrites the file slice 7
    is most likely to touch.
  - **A separate scheduler container:** one more image for a timer.

## R13. A change to `TeamPulse.BuildingBlocks.DynamoDb`: writes

- **Decision:** `DynamoStore<TMarker>` gains `WriteAsync`, the same timeout and failure
  classification as `ReadAsync`, for single-item writes. `DynamoStoreFailure.Classify` returns
  `null` for `ConditionalCheckFailedException` and `TransactionCanceledException`, so they reach the
  caller unchanged: a failed condition is an answer, not an outage. Reads never raise them, so
  Tracking and Challenge are unaffected; their tests stay green.
- **Rationale:** Notification is the first .NET service that writes to DynamoDB. The timeout and
  "store unavailable" mapping belong in the library (D24).
- **Alternatives considered:** calling the client directly in the worker: a second copy of the
  timeout and classification.

## R14. Throughput on the local platform

- **Decision:**
  - **Writes per event:** `HabitCreated`, `HabitArchived`, `HabitCompleted`, `ActivityLogged` and
    `ChallengeJoined`'s participant: 1. A delivered notification: 2 (claim, confirm). A
    `StreakUpdated` below the next milestone and a `ChallengeProgressUpdated` below 3 participants or
    the next milestone: 0.
  - **A member's first done day** therefore costs Notification 3 writes (the logged day, and the
    `first-step` badge message), on top of slice 6's 4, against DynamoDB Local's 8 to 16 a second.
  - **`notifications-load`:** 10 members log at once, and each one's `first-step` entry must be in
    Loki within 10 s at p95 (SC-001); then a run for 50 members with 2 habits each (100 habits,
    half logged) must deliver every reminder within 60 s (SC-002), about 100 writes.
    `NOTIFICATIONS_LOAD_MEMBERS` (default 50) and `NOTIFICATIONS_LOAD_ACTIVE` (default 10) change
    the numbers. Run it on a freshly reset stack.
- **Rationale:** the slice adds the fewest writes the claim protocol allows, and none for events
  that notify nobody.
- **Alternatives considered:** batching claims with `BatchWriteItem`: no conditions, so no claims.

## R15. Testing

- **Decision:**
  - **Unit (no host):** `Milestones`, `ReminderPlan`, the notification identities, the entry
    builder against `notification-entry.schema.json`, the readers (R4's derived samples), the
    options validators, the visibility backoff.
  - **Integration (DynamoDB Local and ElasticMQ containers, one each per test assembly):** every
    handler; the projection under every order of the habit events; a run with logged, missed,
    archived, completed and not-yet-created habits; the claim protocol under concurrent copies, a
    simulated crash between write and confirm (a duplicate, never a loss), and a live lease
    (retryable); the group size; invalid messages to the dead-letter queue with `InvalidEvent`; a
    store outage retried and redriven after 5 receives; the property test (SC-003): at least 100
    random scenarios, every event delivered twice in a shuffled order and the run twice, checking
    that no identity is delivered twice, the highest milestone reached is always delivered, and
    reminders equal `ReminderPlan` over the final state (`NOTIFICATION_PROPERTY_SEED` reruns one
    seed). An in-memory sink records the entries; a test checks the OTLP sink's resource and
    attributes with the in-memory exporter.
  - **Privacy:** `SensitiveValueScan` over every entry, operational log and dead-lettered message
    from the integration tests (SC-005).
  - **Conformance:** the existing `WorkerConformanceTests` (no endpoints but `/health`).
  - **Shared plumbing:** `ElasticMqContainerFixture` in `TeamPulse.BuildingBlocks.Testing`,
    `DynamoStore.WriteAsync` and the classification change in `TeamPulse.BuildingBlocks.Tests`.
  - **Dispatcher (`node --test`):** queue targets in routing, startup checks, forwarding with
    retries, the schedule's next fire time and message, the trigger route, the dead-letter listing
    by queue.
  - **Stack:** `notifications` (in `all`) and `notifications-load` (named only), reading entries
    from Loki by `{teampulse_log_stream="notifications"}`.
- **Rationale:** the rules get plain unit tests (the constitution's gate); everything that depends
  on DynamoDB's conditions runs against DynamoDB Local, as in slices 5 and 6.
- **Alternatives considered:** mocking the AWS clients: the conditions and their failure shapes are
  the point of the tests.

## R16. Local stack changes

- **`compose.yaml`:**
  - **`notification`:** `AWS_REGION`, `Queue__ServiceUrl: http://elasticmq:9324`, `Queue__Url`,
    `Queue__DeadLetterUrl`, `Reminders__ServiceUrl: http://dynamodb-local:8000`,
    `Reminders__TimeoutMs: 5000` (DynamoDB Local pauses, as for Tracking and Challenge),
    `NotificationLog__Target: otlp`. No `depends_on` on the stand-ins: the worker retries polling
    and its handlers fail retryably while they are down. No secrets.
  - **`event-dispatcher`:** `NOTIFICATION_QUEUE_URL`, `NOTIFICATION_DEAD_LETTER_QUEUE_URL`,
    `SCHEDULES_ENABLED`, `SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION` (from `.env`, default the file's).
  - **`smoke`:** `NOTIFICATIONS_LOAD_MEMBERS`, `NOTIFICATIONS_LOAD_ACTIVE`.
- **`infra/local/elasticmq/elasticmq.conf`:** `notification` (visibility 60 s, long polling 20 s,
  redrive to `notification-dlq` after 5 receives) and `notification-dlq`.
- **`infra/local/dynamodb/tables.json`:** `notification-reminders` (`pk`, `sk`, TTL `expiresAt`).
- **`infra/local/loki/config.yaml`:** `limits_config.otlp_config.resource_attributes` indexes
  `teampulse.log_stream`.
- **`infra/local/event-dispatcher/Dockerfile`:** nothing new: `contracts/events/` is already copied.
  The tasks check that `schedules.json` is included.
- **`.env.example`:** the schedule override and the load settings.
- **README:** notifications and reminders, reading them in Grafana, triggering a run, the walkthrough.
- **Rationale:** the same pattern as slices 5 and 6: endpoints and placeholder keys through
  configuration, stand-ins declared in files.

## R17. System design updates (made in this phase)

The decisions start at D26: slice 7 (insights), built in parallel on `006-insights-manager-view`,
adds D25. Until the two branches merge, this branch's decision log skips D25.

- **D26:** Notification's state in one table, `notification-reminders` (R5). Section 3's row.
- **D27:** notification delivery: a dedicated OTLP stream with its own Loki label locally,
  `PutLogEvents` to a dedicated log group in AWS (R9). Sections 5 (privacy row), 6 (observability
  row) and 9.2 (IAM row: `logs:CreateLogStream` and `logs:PutLogEvents` on the group,
  `sqs:SendMessage` on `notification-dlq`, receive, delete and change visibility on the queue).
- **D28:** `ReminderDue` from a scheduled rule on the default bus, straight to the queue, defined in
  `contracts/events/schedules.json` (R10). Section 4.3's catalog row (`source teampulse.scheduler`,
  `data.scheduledAt`) and section 9.1's dispatcher description.
- **D29:** Notification deduplicates notifications, not events (R7). Section 4.3's idempotency
  paragraph.
- **Section 4.3, delivery:** the queue's redrive (5 receives) and the worker's own dead-lettering of
  invalid messages.
- **Section 10:** `contracts/events/schedules.json` and `contracts/notifications/`.

## R18. Privacy review

- **Entries** hold opaque identifiers, kinds, dates, numbers, activity types and correlation data.
  The causing events carry no free text, so no handler has any to leak; the entry builder takes
  typed fields, never raw `data`, and `additionalProperties: false` in the entry schema backs it.
- **Team figures** are written only for teams of 3 or more, from the event's own count, and only to
  that team's participants (R8).
- **Operational logs** (`event_processed`, `event_rejected`, `event_processing_failed`,
  `notification_delivered`, `reminder_run_completed`, `delivery_claim_lost`) carry the event's
  `eventId`, `detailType`, `correlationId`, outcome, kind and counts. `notification_delivered` carries
  the `notificationId`, which is opaque. They never repeat an entry's details (FR-024).
- **Dead-lettered messages** are the events as published, which hold identifiers only.
- **Who can read:** operators only (R9). Managers and administrators have no route to any entry.

## R19. Implementation findings

Recorded while building the slice; each finding names the task that found it.

- **Loki label (T023):** confirmed on the stack. One OTLP log record sent to
  `otel-collector:4318/v1/logs` from inside the Compose network, with the resource attributes
  `service.name = notification` and `teampulse.log_stream = notifications`, is returned by
  `{teampulse_log_stream="notifications"}` within seconds, beside the default `service_name` label.
  Log attributes such as `kind` come back as structured metadata. R9's fallback
  (`service.name = notification-delivery`) isn't needed, so `OtlpNotificationSink`, the Loki
  configuration and `contracts/notification-delivery.md` stay as designed.
- **ElasticMQ readiness (T018):** the container's HTTP wait strategy never matched, so
  `ElasticMqContainerFixture` waits for the `ElasticMQ server (…) started` log line instead, and
  builds queue URLs from the mapped port, because ElasticMQ's own URLs name the port inside the
  container.
- **Dead-letter tests (T021):** the dispatcher's queue dead-letter tests are in
  `test/queue-dead-letters.test.ts`, beside the function ones in `test/dead-letters.test.ts`.
- **Milestone release (T041):** the release has to return `highest` to its value before the claim,
  including after a takeover of a crashed copy's claim, whose own `highest` is already the
  milestone. The record therefore keeps `previous` while a delivery is in progress, set by the
  first claim and left alone by a takeover, which is a second conditional update. A release sets
  `highest = previous` rather than deleting the item, so `highest = 0` stands for "nothing
  announced" (data-model.md section 5).
- **Reminder run failures (T030):** after the first member's delivery fails, the run starts no new
  delivery but lets those in flight finish instead of cancelling them, so no claim is left held for
  its lease and the retry reminds only the members not reminded yet.
- **Operator stories (T051 to T054):** `CorrelationTests`, `LogPrivacyTests` and
  `EndpointEnumerationTests` passed against the worker as built, so T054 changed no production
  code. The host's routes are `/health` and the platform's anonymous catch-all from
  `UseTeamPulseDefaults` (`{**path}`), which answers 404; the enumeration test allows exactly those
  two. A dead-lettered message keeps its body unchanged (D22), so the privacy test scans its
  attributes, which name the check and the path only.
- **Property test (T056):** 100 seeded scenarios in one worker, about 3 minutes plus the
  containers' start. Joins go first, in their own shuffled phase: a join arriving after an update
  misses it by design (spec US3 scenario 6), which the property would otherwise have to model.
- **CI (T061):** `.github/workflows/ci.yml` needs no change. Its `dotnet test` runs every test
  project, so the Notification container tests (DynamoDB Local and ElasticMQ through Testcontainers)
  run on the GitHub runner's Docker, and `docker compose run --rm smoke` (`all`) includes
  `notifications`.
- **A busy local DynamoDB (T035, T036):** DynamoDB Local answers some writes after the worker's
  5 s timeout whenever the challenge processor writes at the same time, even on a quiet host. A
  claim written server-side then looked like `store_unavailable` to the worker, and its own retry
  found the claim held until the 30 s lease expired (`claim_held`): delivered once, but about 40 s
  late, which failed the `notifications` smoke check's 15 s join wait. The claim, confirm and
  release writes are now retried with the same token (R7, `Store/ClaimWrites`), and the claim
  conditions accept their own token, so a landed write is recognised at once. Exactly once is
  unchanged: every claim has a fresh token. `DeliveryClaimTests` and `MilestoneRecordTests` cover
  it with a client whose chosen `UpdateItem` calls land and then time out. The challenge
  processor, timing out under the same load, republished `BadgeAwarded`, and the copies were
  absorbed as `duplicate`. The `notifications` smoke check waits up to 60 s for its setup events.
- **The SDK's own timeout (T057):** `AmazonDynamoDBConfig.Timeout` is set to the store's timeout,
  and when it fires before the store's own cancellation the SDK throws `System.TimeoutException`
  (checked against a listener that never answers), which `DynamoStoreFailure.Classify` didn't know:
  the worker logged `unexpected` instead of `store_unavailable`, and Tracking's and Challenge's
  reads would have answered 500 instead of 503. It is now kind `timeout`.
- **Stack results (T035 to T057, 2026-12-04, with the claim retry):** the dispatcher loads 13
  routing rules (5 Lambda, 8 queue) and arms `reminder-due-daily`; `smoke notifications` passed all
  14 steps and `smoke all` all 105 checks. `smoke notifications-load` on a freshly reset stack
  missed SC-001 (p95 join 20 s, badge 25 s, streak 14 s) with the worker spending its time on
  DynamoDB Local timeouts, but slice 6's `challenges-load` missed its own 5 s budget the same way
  on the same stack (p95 20 s) with a host load average of 9 to 12 from two full stacks: the
  latency checks need a quiet host and are still open.
- **Checks (T062, 2026-12-05):**
  - `dotnet build`: no warnings. `dotnet test`: 944 tests, one failure (run one test project at
    a time, because the host was short of memory). Tracking's
    `An_unreachable_store_is_503_within_the_timeout` returned a correct 503 of kind `timeout` in
    1.2 s. Its stopwatch also covered starting a new test host, though, which took 6 to 10 s on
    this host. The test now starts the host before starting its stopwatch, and passes.
  - `npm run build` and `npm run lint` are clean. `npm test` passes all 646 tests (ui-components
    119, web 244, lambda-shared 26, streak-processor 40, challenge-processor 87, event-dispatcher
    130).
  - The stack, with notification, tracking and challenge rebuilt for the classifier fix:
    `smoke all` passed 104 of 105 checks, and `smoke notifications` passed all 14 steps right after.
  - The failed check was the first reminder step, which waited 15 s. That run was the first for its
    date on a stack holding every earlier smoke run's members, so it reminded 49 members and took
    16.2 s on a cold DynamoDB Local. The step now gets the reminder run's own limit, 60 s (SC-002).
  - Rerunning `smoke all` with that change, and `smoke notifications-load` on a reset stack, was
    stopped for low host memory before it started.
- **After rebasing onto slice 7 (T062, 2026-12-05):**
  - Fourteen files conflicted, and every one kept both slices' changes. `routing.json` now has 16
    rules (8 Lambda, 8 queue), and `tables.json` has 5 tables. The dispatcher tests expect
    `ActivityLogged` to reach 4 consumers, and `StreakUpdated` and `HabitCompleted` 3 each.
  - The combined branch broke 6 of Insight's contract tests. This slice taught
    `ContractSchema` to check `const`, which it used to ignore. Insight's contract is the only one
    with a boolean `const` (`withheld: false` and `withheld: true` pick the `oneOf` branch). The
    OpenAPI library keeps that value as .NET's `False`, so the text comparison rejected every
    correct figure. Booleans are now compared by value, and a `ContractSchemaTests` case covers it.
  - `dotnet build`: no warnings. `dotnet test`: 1029 tests, and the 6 above were the only failures.
    After the fix, BuildingBlocks passes 232 of 232 and Insight 91 of 91.
  - `npm run build` and `npm run lint` are clean. `npm test` passes all 794 tests (ui-components
    165, web 286, lambda-shared 26, streak-processor 40, challenge-processor 87,
    analytics-aggregator 59, event-dispatcher 131). The three DynamoDB-backed workspaces were
    rerun, because WSL restarted during the first run and their containers couldn't start.
  - The stack, with every image rebuilt: the dispatcher loads 16 routing rules. `smoke all` passes
    121 of 121 checks, `insights` included, and `smoke notifications` passes 14 of 14.
  - `smoke notifications-load` on a freshly reset stack measured joins at p95 13.1 s and badges at
    p95 19.1 s. Both miss SC-001's 10 s, with both stacks running on this host (load average 11 to
    19). The run was stopped for low host memory before the streak and reminder phases. T057 stays
    open for a quiet host.
- **Final runs on a quiet host (T057, T062, T063, 2026-12-05),** with the other TeamPulse stack
  stopped:
  - New containers, the smoke runner included, reached nothing (`fetch failed` after 10 s) while
    every service stayed healthy. A WSL stop during a container removal had left a drop rule in the
    `raw` table for an address on a bridge that no longer existed. Deleting that rule fixed it;
    CLAUDE.md ("Local stack") says how to find it.
  - The Habit service answered 500 when members of one team created habits at once: Postgres's
    predicate locks cover whole index pages, so on a small table the serializable creates abort one
    another although their checks don't overlap, and five attempts weren't enough.
    `HabitUnitOfWork` now makes 10 attempts with a growing, jittered delay (20 ms times a random
    factor up to 2^attempt, at most 64). `HabitEndpointTests` gains
    `Twenty_members_creating_at_once_all_succeed`.
  - `notifications-load` now runs its reminder phase only when setup finished, so a failed setup
    can't pass with nothing measured. It also starts with one unmeasured member of another team
    logging a first day: on a just-started stack the first badge took long enough to push the badge
    p95 to 10.3 s.
  - `smoke notifications-load` on a freshly reset stack passes every step: joins p95 5.2 s, badges
    p95 5.7 s, 3-day streaks p95 7.6 s (SC-001, 10 s), and the reminder run delivered 37 of 37
    expected reminders in 2.1 s (SC-002, 60 s). Peak memory: worker 60.4 MiB, dispatcher 60.1 MiB,
    DynamoDB Local 186 MiB.
  - The quickstart on a fresh installation (T063): `down -v` and `up -d --build --wait` took 98 s.
    Section 1 matched (16 rules, the table created, the schedule armed, an empty dead-letter queue),
    and sections 2 to 6 and 8 passed all 14 checks in 37.6 s. SC-007 (from the first request to
    the badge and the reminder found) took 6.2 s, and 144 s from the reset: well under 10 minutes.
    Section 1 now quotes the dispatcher's `Armed reminder-due-daily for …` line, and section 7
    says to run the load check with no second stack on the machine.
  - `dotnet build`: no warnings. The Habit tests pass 144 of 144, the new one included. On the stack
    with every change built in, the dispatcher loads 16 routing rules, `smoke all` passes 121 of
    121 checks and `smoke notifications` 14 of 14.
- **Memory (T061):** under `notifications-load` the worker peaked at 61.5 MiB and the dispatcher at
  59.2 MiB (DynamoDB Local 187 MiB), well under their 192 MiB limits: no change.
- **Seen on the stack, outside this slice:** Tracking's first `PUT` of a day entry on a fresh
  container took over 10 s (its first call to the Habit service, which answered in 79 ms, waited
  about 6.5 s for a connection), so the `notifications` smoke check's first badge step timed out
  once on a cold stack and passed on the warm one. Ten members of one team creating habits at once
  made the Habit service answer 500 twice: Postgres serialization failures (40001) outlasted its
  retries. That one is fixed (see the final runs above).
