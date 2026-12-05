# Data Model: Notifications and Reminders

**Phase 1 output for [plan.md](plan.md).** Sections 1 to 5 are the item kinds in the DynamoDB table
`notification-reminders` (research R5, decision D26): keys `pk` (string) and `sk` (string), TTL
attribute `expiresAt` (epoch seconds), on-demand capacity locally. Only the Notification worker
reads or writes it.

Dates are `YYYY-MM-DD`. Times are ISO 8601 UTC. Identifiers are lower-case UUIDs.

## 1. Habit record (`HabitRecord`, `pk = HABITS`, `sk = HABIT#<userId>#<habitId>`)

The worker's copy of a member's habit, used only to decide reminders (spec FR-011).

| Attribute | Type | Rule |
|---|---|---|
| `userId` | string | The owner, from the event |
| `habitId` | string | From the event |
| `activityType` | string | From the event |
| `createdOn` | string (date) | UTC date of `HabitCreated`'s `occurredAt`. Absent on a tombstone that arrived first |
| `status` | `active` \| `inactive` | See transitions |
| `expiresAt` | number | Only when `inactive`: 30 days after the write |

**Transitions** (each a single `UpdateItem`, research R6):

| Event | Update | Result in any order |
|---|---|---|
| `HabitCreated` | `SET userId, habitId, activityType, createdOn, #status = if_not_exists(#status, :active)` | Active, unless a close arrived first |
| `HabitArchived`, `HabitCompleted` | `SET userId, habitId, activityType, #status = :inactive, expiresAt = :in30days` | Inactive for good |

There is no transition from `inactive` back to `active`.

## 2. Logged day (`LoggedDay`, `pk = LOGGED#<date>`, `sk = HABIT#<habitId>`)

That a habit has an entry, done or missed, for a day (FR-012). Written by `ActivityLogged` with a
`PutItem`, whatever the habit record says or whether it exists.

| Attribute | Type | Rule |
|---|---|---|
| `userId` | string | The owner |
| `expiresAt` | number | `activityDate` + 8 days, at 00:00 UTC |

A reminder run more than 7 days old is stale (section 7), so the item outlives every run that can
ask about it.

## 3. Challenge participant (`Participant`, `pk = PARTICIPANTS#<challengeId>#<teamId>`, `sk = USER#<userId>`)

That a member takes part in a challenge for a team, used only to address team milestones (FR-017).
Written by `ChallengeJoined` with a `PutItem`.

| Attribute | Type | Rule |
|---|---|---|
| `joinedOn` | string (date) | From the event |
| `expiresAt` | number | `endDate` + 30 days |

## 4. Delivery claim (`DeliveryClaim`, `pk = DELIVERY#<notificationId>`, `sk = DELIVERY`)

Makes each exact notification (`reminder`, `badge-awarded`, `challenge-joined`) delivered once
(FR-009, research R7).

| Attribute | Type | Rule |
|---|---|---|
| `state` | `pending` \| `delivered` | |
| `claimToken` | string | A UUID per claim. Only while `pending` |
| `leaseUntil` | string (time) | Claim time + 30 s. Only while `pending` |
| `claimedAt`, `deliveredAt` | string (time) | |
| `expiresAt` | number | Reminders only: the reminder's day + 10 days. Absent otherwise (kept) |

**Claim protocol:**

| Step | Operation | Condition | On condition failure |
|---|---|---|---|
| Claim | `UpdateItem SET state = pending, claimToken, leaseUntil, claimedAt` | `attribute_not_exists(pk) OR (state = :pending AND (leaseUntil < :now OR claimToken = :token))` | Old `state = delivered`: duplicate, stop. Old `pending` with a live lease and another token: retryable failure |
| Write | The sink writes the entry (section 8) | | Release (below), retryable failure |
| Confirm | `UpdateItem SET state = delivered, deliveredAt REMOVE claimToken, leaseUntil` | `claimToken = :token` | Log `delivery_claim_lost`; the other copy may write again |
| Release | `DeleteItem` | `claimToken = :token` | Ignored |

A claim, confirm or release write that the store doesn't answer in time may still have landed. It
is retried with the same token, three attempts in all (research R7): the claim's `claimToken =
:token` branch accepts this claim's own landed write, and a confirm retry that finds the claim
`delivered` with no token left counts as confirmed. Milestone records (section 5) do the same.

## 5. Milestone record (`MilestoneRecord`, `pk = MILESTONE#streak#<habitId>` or `MILESTONE#team#<challengeId>#<teamId>`, `sk = MILESTONE`)

The highest milestone announced for one habit's streak, or one team in one challenge (FR-014,
FR-018). Every milestone at or below `highest` counts as announced.

| Attribute | Type | Rule |
|---|---|---|
| `highest` | number | A streak milestone (days) or a team milestone (percent) |
| `pending` | number | The milestone being delivered. Only during delivery |
| `claimToken` | string | Only during delivery |
| `leaseUntil` | string (time) | Claim time + 30 s. Only during delivery |
| `previous` | number | `highest` before this claim, 0 when there was none. Only during delivery |

**Claiming milestone `m`:** `UpdateItem SET previous = if_not_exists(highest, 0), highest = :m,
pending = :m, claimToken, leaseUntil` with condition `attribute_not_exists(highest) OR highest < :m`.
On failure, when the old item has `pending = :m`, a takeover is tried: `SET claimToken, leaseUntil`
with condition `pending = :m AND (leaseUntil < :now OR claimToken = :token)`, which keeps
`previous` (the token branch is this claim's own retried write, section 4); if that fails too, the
live lease is retryable. Anything else means `m` is already announced or superseded, and nothing is
delivered. **Confirming:** `REMOVE pending, claimToken, leaseUntil, previous` with condition
`claimToken = :token`. **Releasing** after a sink failure: `SET highest = previous REMOVE pending,
claimToken, leaseUntil` with condition `claimToken = :token`; `highest = 0` means nothing announced
(research R19).

## 6. Milestone rules (`Milestones`, `Rules/Milestones.cs`)

Pure, no I/O.

| Rule | Thresholds | Input | Output |
|---|---|---|---|
| Streak | 3, 7, 14, 30, 60, 100 (days) | `currentStreak` | The highest threshold ≤ the input, or none |
| Team | 25, 50, 75, 100 (percent) | `percentComplete`, `participants` | None when `participants < 3`; otherwise the highest threshold ≤ `percentComplete`, or none |

The minimum group size, 3, is a constant beside the thresholds, named after constitution Principle
I and system design section 13 (Q7).

## 7. Reminder plan (`ReminderPlan`, `Rules/ReminderPlan.cs`) and the run

Pure. **Input:** the day, the habit records, and the habit identifiers logged for that day.
**Output:** one reminder per member who has at least one open habit: `status = active`, `createdOn`
present and on or before the day, and no logged day. Each lists its open habits, sorted by
`habitId`. Members are sorted by `userId`.

**The run** (`ReminderDue`, research R6):

| Step | Rule |
|---|---|
| Day | The UTC date of `data.scheduledAt` |
| Stale | Day earlier than the worker's UTC today minus 7 days: deliver nothing, outcome `stale` |
| Read | `Query pk = HABITS` (all pages), `Query pk = LOGGED#<day>` (all pages) |
| Plan | `ReminderPlan` |
| Deliver | One claim per member (section 4), identity `reminder:<userId>:<day>`, at most 8 at once |
| Outcome | `applied` when at least one reminder was delivered, else `unchanged` |

## 8. Notification entry (`NotificationEntry`)

Canonical schema: [`contracts/notifications/notification-entry.schema.json`](../../contracts/notifications/notification-entry.schema.json).
Where it is written and how it is read: [contracts/notification-delivery.md](contracts/notification-delivery.md).

| Field | Type | Rule |
|---|---|---|
| `schemaVersion` | integer | 1 |
| `notificationId` | string | The identity (below) |
| `kind` | string | `reminder`, `streak-milestone`, `badge-awarded`, `challenge-joined`, `team-milestone` |
| `userId` | string | The member the notification is for |
| `about` | string (date) | Reminders: the reminder's day. Others: the UTC date of the causing event's `occurredAt` |
| `details` | object | Per kind (below), no other members |
| `deliveredAt` | string (time) | When the sink wrote it |
| `eventId` | string | The causing event's `eventId` |
| `correlationId` | string | The causing event's `correlationId` |
| `traceId` | string | From the causing event's `traceparent`, when it has one |

| `kind` | `notificationId` | `details` |
|---|---|---|
| `reminder` | `reminder:<userId>:<date>` | `openHabits`: array of `{ habitId, activityType }`, at least one |
| `streak-milestone` | `streak-milestone:<habitId>:<milestone>` | `habitId`, `milestone`, `activityType` (when known) |
| `badge-awarded` | `badge-awarded:<userId>:<badgeId>` | `badgeId` |
| `challenge-joined` | `challenge-joined:<userId>:<challengeId>` | `challengeId`, `activityType`, `startDate`, `endDate`, `target` |
| `team-milestone` | `team-milestone:<userId>:<challengeId>:<milestone>` | `challengeId`, `teamId`, `milestone`, `percentComplete`, `participants` |

## 9. Consumed events and what each handler does

Schemas in `contracts/events/`. Every one arrives through the notification queue (section 10).

| `detail-type` (`source`) | Store writes | Notification |
|---|---|---|
| `HabitCreated` (`teampulse.habit`) | Habit record (section 1) | None |
| `HabitArchived`, `HabitCompleted` (`teampulse.habit`) | Habit record → inactive | None (FR-016) |
| `ActivityLogged` (`teampulse.tracking`) | Logged day (section 2) | None (FR-016) |
| `StreakUpdated` (`teampulse.tracking`) | Milestone record, when a new milestone is reached | `streak-milestone` to `userId` |
| `BadgeAwarded` (`teampulse.challenge`) | Delivery claim | `badge-awarded` to `userId` |
| `ChallengeJoined` (`teampulse.challenge`) | Participant (section 3), delivery claim | `challenge-joined` to `userId` |
| `ChallengeProgressUpdated` (`teampulse.challenge`) | Nothing when `participants < 3`. Otherwise milestone record, when a new milestone is reached | `team-milestone` to each participant |
| `ReminderDue` (`teampulse.scheduler`) | Delivery claims | `reminder` per member with open habits |

**New schema:** [`contracts/events/reminder-due.schema.json`](../../contracts/events/reminder-due.schema.json).
`data` is `{ "scheduledAt": "<date-time>" }`, nothing else (research R10).

## 10. Queue message and dead-lettered message

**The notification queue** (`notification`, standard SQS; ElasticMQ locally):

| Setting | Value |
|---|---|
| Visibility timeout | 60 s |
| Receive wait | 20 s (long polling) |
| Retention | 4 days (the SQS default) |
| Redrive | To `notification-dlq` after 5 receives |

**Message body:** the EventBridge event as EventBridge delivers it to an SQS target, the same shape
the Lambda targets receive (`version`, `id`, `detail-type`, `source`, `account`, `time`, `region`,
`resources`, `detail`). `detail` is the envelope. Scheduled messages have the same shape (research
R10). No message attributes.

**Dead-lettered message** (`notification-dlq`):

| Moved by | Body | Attributes |
|---|---|---|
| The worker, for a never-retry failure | Unchanged | `RequestID` (a UUID), `ErrorCode` = `InvalidEvent`, `ErrorMessage` naming the check and the path, never a value |
| Redrive, after 5 receives | Unchanged | None |

## 11. Schedule (`Schedule`, `contracts/events/schedules.json`)

Canonical schema: [`contracts/events/schedules.schema.json`](../../contracts/events/schedules.schema.json).

| Field | Rule |
|---|---|
| `name` | `^[a-z0-9-]{1,64}$`, unique |
| `expression` | `cron(<minute> <hour> * * ? *)`: daily at a UTC time |
| `source` | `^teampulse\.[a-z][a-z-]*$` |
| `detailType` | As in routing rules |
| `schemaVersion` | Integer ≥ 1 |
| `target` | `{ "type": "sqs", "queue": "notification" }` |

The one schedule: `reminder-due-daily`, `cron(0 17 * * ? *)`, `teampulse.scheduler`, `ReminderDue`,
version 1. Its message is described in research R10 and [contracts/queue-delivery.md](contracts/queue-delivery.md).

## 12. Routing rules (`RoutingRule`, `contracts/events/routing.json`)

Eight new rules, one target each, `{ "type": "sqs", "queue": "notification" }`:

| Rule | Source | Detail type |
|---|---|---|
| `habit-created-to-notification` | `teampulse.habit` | `HabitCreated` |
| `habit-archived-to-notification` | `teampulse.habit` | `HabitArchived` |
| `habit-completed-to-notification` | `teampulse.habit` | `HabitCompleted` |
| `activity-logged-to-notification` | `teampulse.tracking` | `ActivityLogged` |
| `streak-updated-to-notification` | `teampulse.tracking` | `StreakUpdated` |
| `challenge-joined-to-notification` | `teampulse.challenge` | `ChallengeJoined` |
| `challenge-progress-updated-to-notification` | `teampulse.challenge` | `ChallengeProgressUpdated` |
| `badge-awarded-to-notification` | `teampulse.challenge` | `BadgeAwarded` |

The five existing rules are unchanged.

## 13. Log events (`LogEvent`)

Operational logs: stdout JSON and OTLP, as every service. Never an entry's `details`, an activity
type, a date of a person's activity, a streak value or a percent (FR-024).

| `eventName` | Who | Fields beyond the defaults |
|---|---|---|
| `event_processed` | Worker | `eventId`, `detailType`, `correlationId`, `outcome` (`applied`, `unchanged`, `duplicate`, `stale`), `durationMs` |
| `event_rejected` | Worker | `detailType` (when readable), `correlationId` (when readable), `errorMessage` (the check, never a value) |
| `event_processing_failed` | Worker | `eventId`, `detailType`, `correlationId`, `receiveCount`, `retryInSeconds`, `errorKind` (`store_unavailable`, `sink_failed`, `claim_held`, `unexpected`) |
| `notification_delivered` | Worker | `notificationId`, `kind`, `eventId`, `correlationId` |
| `delivery_claim_lost` | Worker | `notificationId`, `kind` |
| `reminder_run_completed` | Worker | `day`, `members`, `reminded`, `alreadyReminded`, `durationMs`, `correlationId` |
| `queue_receive_failed` | Worker | `errorKind` |
| `dead_letter_send_failed` | Worker | `eventId`, `errorKind` |
| `event_forwarded` | Dispatcher | `queue`, `busEventId`, `eventId`, `detailType`, `correlationId`, `attempt` |
| `event_forward_failed` | Dispatcher | as above, `errorCode`, `final` (true when no attempts are left) |
| `schedule_fired` | Dispatcher | `schedule`, `queue`, `eventId`, `scheduledAt`, `trigger` (`timer` or `local-run`) |

## 14. Configuration settings (`ConfigurationSetting`)

**Worker** (environment only; invalid values stop startup with a message naming the setting):

| Setting | Default | Local value | AWS |
|---|---|---|---|
| `AWS_REGION` | none | `us-east-1` | The task's region |
| `Queue__Url` | none (required) | `http://elasticmq:9324/000000000000/notification` | The queue URL |
| `Queue__DeadLetterUrl` | none (required) | `…/notification-dlq` | The dead-letter queue URL |
| `Queue__ServiceUrl` | unset | `http://elasticmq:9324` (placeholder keys) | Unset (task role) |
| `Queue__MaxConcurrency` | 10 | | 1–50 |
| `Queue__WaitTimeSeconds` | 20 | | 0–20 |
| `Queue__VisibilityTimeoutSeconds` | 60 | | 30–600; the heartbeat extends by this much |
| `Reminders__TableName` | `notification-reminders` | | |
| `Reminders__ServiceUrl` | unset | `http://dynamodb-local:8000` | Unset |
| `Reminders__TimeoutMs` | 2000 | 5000 | 2000 |
| `NotificationLog__Target` | none (required) | `otlp` | `cloudwatch` |
| `NotificationLog__LogGroupName` | none | | `/teampulse/notifications` (required with `cloudwatch`) |
| `NotificationLog__FlushTimeoutMs` | 5000 | | 500–30000 |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | as today | `http://otel-collector:4317` | Unset. Required with `otlp` |

**Dispatcher** (new):

| Setting | Default | Rule |
|---|---|---|
| `NOTIFICATION_QUEUE_URL` | none | Required while a routing rule or schedule targets the `notification` queue |
| `NOTIFICATION_DEAD_LETTER_QUEUE_URL` | none | Optional; enables `GET /_local/dead-letters?queue=notification` |
| `SCHEDULES_FILE` | `/app/contracts/events/schedules.json` | |
| `SCHEDULES_ENABLED` | `true` | `false` disables the timers; the local run route still works |
| `SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION` | the file's | A daily `cron(...)` as in section 11 |

**Smoke:** `NOTIFICATIONS_LOAD_MEMBERS` (default 50), `NOTIFICATIONS_LOAD_ACTIVE` (default 10),
`LOKI_URL` (as today).
