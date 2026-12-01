# Data Model: Event Pipeline and Streaks

This slice adds Event Tracking's streak store, the records every consumer keeps, the streak rules,
the `StreakUpdated` event, the first routing rule, the dead-letter message, and the settings the
dispatcher, the streak processor and Tracking need. Tasks cite fields as `<Entity>.<field>`, using
the entity names in the section headings.

The HTTP shapes are defined in [`contracts/openapi/tracking.yaml`](../../contracts/openapi/tracking.yaml).
The event payloads are defined in [`contracts/events/`](../../contracts/events/). The envelope, the
error format and the log entry format are those of slices 2 and 4. This document states only what
changes.

Every item in sections 1 to 3 lives in one DynamoDB table, **`tracking-streaks`**, owned by Event
Tracking (system design section 3). Only `streak-processor` writes to it. Tracking only reads its
streak items. No other service or Lambda touches it (Principle II, FR-018).

**Table:** partition key `pk` (S), sort key `sk` (S), TTL attribute `expiresAt` (N, epoch
seconds). There are no secondary indexes. The table is created locally by the dispatcher from
`infra/local/dynamodb/tables.json` (research R10), and by the CDK in slice 9.

## 1. Streak (`Streak`, `sk = STREAK#<habitId>`)

One per member per habit that has had at least one entry processed (FR-012).

| Attribute | Type | Rule |
|---|---|---|
| `pk` | S | `USER#<userId>`. The habit owner's token `sub` |
| `sk` | S | `STREAK#<habitId>` |
| `userId` | S | UUID, as in the key |
| `teamId` | S | UUID. The `teamId` of the latest processed `ActivityLogged` |
| `habitId` | S | UUID, as in the key |
| `currentStreak` | N | ≥ 0. The processor's value (section 4): the run ending on `latestDoneDate`, or 0 when a missed day is logged after it. **Not** lapse-adjusted |
| `longestStreak` | N | ≥ `currentStreak`. The longest run in the stored day statuses |
| `latestDoneDate` | S or absent | `YYYY-MM-DD`, the habit's latest `done` day. Absent when there is none |
| `version` | N | Starts at 1. Goes up by 1 on every write. Every write is conditioned on the value read (research R6) |
| `updatedAt` | S | ISO 8601 UTC. When the processor last wrote the item |

**Read rule (Tracking, `StreakSnapshot.CurrentOn(today)`):**
- The current streak is `currentStreak` when `latestDoneDate` is on or after `today − 1`,
  otherwise 0.
- The longest streak is `longestStreak` as stored.
- No item → `0` and `0` ("no streak yet").

## 2. Day status (`DayStatus`, `sk = DAY#<habitId>#<YYYY-MM-DD>`)

The processor's own copy of each logged day, so it can recompute a habit's runs whatever order
changes arrive in (research R6, R7). It is kept for the habit's whole life, with no `expiresAt`
(clarification Q3).

| Attribute | Type | Rule |
|---|---|---|
| `pk` | S | `USER#<userId>` |
| `sk` | S | `DAY#<habitId>#<activityDate>` |
| `status` | S | `done` or `missed`. The `ActivityLogged` `data.status` |
| `changedAt` | S | ISO 8601 UTC. The envelope's `occurredAt` of the change that set this status |
| `eventId` | S | UUID. That change's envelope `eventId`, the tie-breaker |

**Replacement rule (FR-014):** an incoming change for the same day replaces the item only when
`occurredAt > changedAt`, or when they are equal and `eventId > eventId(stored)` (ordinal string
comparison). Otherwise the change is **stale**: it is recorded as processed (section 3) and
changes nothing.

## 3. Processed-event record (`ProcessedEvent`, `pk = PROCESSED#<consumer>#<eventId>`)

Written by the shared consumer module (`@teampulse/lambda-shared`) for every consumer, in that
consumer's own table. For `streak-processor` that is `tracking-streaks` (FR-009, research R5).

| Attribute | Type | Rule |
|---|---|---|
| `pk` | S | `PROCESSED#<consumer>#<eventId>`. `consumer` is the function name |
| `sk` | S | `PROCESSED` |
| `consumer` | S | The function name |
| `eventId` | S | The incoming envelope's `eventId` |
| `processedAt` | S | ISO 8601 UTC |
| `outcome` | S | `applied` (state changed) or `stale` (FR-014's older change) |
| `outgoing` | L of M | The events this change publishes. Each element holds `source`, `detailType` and `detail` (the full envelope as a JSON string). Empty when nothing is published |
| `sentAt` | S or absent | ISO 8601 UTC. Set when the bus has accepted every `outgoing` event. Set at creation when `outgoing` is empty |
| `expiresAt` | N | `processedAt` + 7 days, in epoch seconds |

**Lifecycle:**

```text
(none) ──commit with the state change, condition attribute_not_exists(pk)──▶ written, sentAt absent
written, sentAt absent ──PutEvents accepted every outgoing event──▶ sent (sentAt set)
written, sentAt absent ──redelivery──▶ PutEvents with the stored envelopes (same eventIds) ──▶ sent
sent ──redelivery──▶ no change, nothing published
any ──expiresAt passed──▶ deleted by DynamoDB TTL (within about 48 h)
```

## 4. Streak rules (`StreakRules`)

Defined once in `backend/services/tracking/streak-rules/README.md`, with the shared example cases
in `cases.json` next to it (FR-015, research R7). `days` are a habit's day statuses (section 2).

| Term | Definition |
|---|---|
| Run | A maximal sequence of consecutive calendar days whose statuses are all `done`. A `missed` day or a day with no status ends it |
| `latestDoneDate` | The latest day with status `done`, or none |
| `longestStreak` | The length of the longest run, or 0 |
| `currentStreak` (processor) | 0 when there is no done day, or when any day after `latestDoneDate` has status `missed`. Otherwise the length of the run ending on `latestDoneDate` |
| Current streak (read) | `currentStreak` when `latestDoneDate ≥ today − 1`, otherwise 0. `today` is the member's calendar day, validated as in section 8 |
| Changed (FR-017) | `(currentStreak, longestStreak)` after the change differs from the stored pair, or from `(0, 0)` when there was no Streak item |

**Case format (`cases.json`):** an array of objects with `name`, `entries`
(`[{ "date": "YYYY-MM-DD", "status": "done" | "missed" }]`), `today` and `expected`.
`expected` holds `processor` (`currentStreak`, `longestStreak`, `latestDoneDate` or `null`) and
`read` (`currentStreak`, `longestStreak`). The TypeScript tests check `processor`, and the C# tests
check `read` from the `processor` values and `today`.

**Minimum cases:**
- no entries
- one done day today
- three consecutive done days ending today
- the same three ending yesterday, with today unlogged
- the same three with today missed
- a run ending two days ago (lapsed)
- a gap day unlogged
- the gap filled late
- a done day inside a run changed to missed
- a first entry missed
- two runs where the earlier one is longest

## 5. Events (`IntegrationEvent`)

| `detail-type` | `source` | Schema | `data` fields | Published by |
|---|---|---|---|---|
| `ActivityLogged` | `teampulse.tracking` | [`activity-logged.schema.json`](../../contracts/events/activity-logged.schema.json) (unchanged) | as slice 4 | Tracking's outbox. **Consumed** by `streak-processor` from this slice |
| `StreakUpdated` | `teampulse.tracking` | [`streak-updated.schema.json`](../../contracts/events/streak-updated.schema.json) (new, `schemaVersion` 1) | `userId`, `teamId`, `habitId`, `currentStreak`, `longestStreak` | `streak-processor`, when the streak changed (section 4) |

**Field rules for `StreakUpdated`:**
- The values are the Streak item's after the change (section 1). `currentStreak` is not
  lapse-adjusted: it means "the run ending on the latest done day, as the entries now stand"
  (research R7). The schema description says so.
- The envelope's `correlationId` is the incoming `ActivityLogged`'s. Its `traceparent` is the
  processing span's, or the incoming one when no tracing SDK is registered (FR-010).
- No date, no status and no name. `additionalProperties: false`.

## 6. Routing rule (`RoutingRule`)

`contracts/events/routing.json` (schema unchanged) gains its first rule (FR-001, FR-002):

| `name` | `source` | `detailType` | `targets` |
|---|---|---|---|
| `activity-logged-to-streak-processor` | `teampulse.tracking` | `ActivityLogged` | `[{ "type": "lambda", "function": "streak-processor" }]` |

`HabitCreated`, `HabitCompleted`, `HabitArchived` and `StreakUpdated` match no rule. They are
accepted, recorded and logged as `event_unrouted`.

## 7. Delivery and dead-lettered message (`Delivery`, `DeadLetter`)

**Delivery (dispatcher only, in memory):** one per accepted entry per matching target.

| Field | Rule |
|---|---|
| `event` | The EventBridge-shaped event: `version: "0"`, `id` (the bus event ID), `detail-type`, `source`, `account: "000000000000"`, `time`, `region`, `resources: []`, `detail` |
| `function` | The routing target's function name |
| `attempt` | 1, then 2 and 3 for the retries (`DELIVERY_RETRY_ATTEMPTS`, default 2) |
| `nextAttemptAt` | After a failure: `DELIVERY_RETRY_BASE_DELAY_MS × 2^(attempt−1)` |

```text
pending ──handler resolves──▶ delivered
pending ──handler throws or times out, retries left──▶ waiting ──delay──▶ pending (attempt + 1)
pending ──handler throws or times out, no retries left──▶ dead-lettered
```

**Dead-lettered message (SQS, queue `<function>-dlq`):** Lambda's dead-letter format (research R3).

| Part | Content |
|---|---|
| Body | The EventBridge-shaped event, unchanged, as JSON |
| `RequestID` (attribute, String) | The dispatcher's invocation ID (a UUID), or the Lambda request ID in AWS |
| `ErrorCode` (attribute, String) | `"200"` (function error, as Lambda reports it), `"Timeout"` (local timeout), or `"InvalidEvent"` (sent by the consumer module, with no retries) |
| `ErrorMessage` (attribute, String) | At most 1,024 characters. An error type and message, or the first schema problem. It never contains event `data` values |

**Listing (`GET /_local/dead-letters`):** see [contracts/dispatcher-delivery.md](contracts/dispatcher-delivery.md).

## 8. Validation rules (`FieldRule`)

These extend slice 4's data model section 8.

| Field | Operation | Rule | Message |
|---|---|---|---|
| `today` | both streak reads | required, `YYYY-MM-DD`, a real date, from `utcToday − 1` to `utcToday + 1` | "Send today's date from your device." |
| `habitId` | `getStreak` | a UUID (route constraint) | as slice 4 |
| `page`, `pageSize` | `listStreaks` | as slice 3, `pageSize` 1–100 | as slice 3 |

## 9. Log events (`LogEvent`)

These extend slice 4's data model section 6, under the same privacy rule.
- **What entries may carry:** opaque IDs and counts only.
- **What they never carry:**
  - a habit name, description or token
  - an entry's status
  - an activity type
  - a streak value: next to a user ID, a streak length says how one person is doing (Principle I)
  - event `data`

| `eventName` | Emitter | `level` | `fields` | `when` |
|---|---|---|---|---|
| `event_routed`, `event_unrouted` | dispatcher | Information | as slice 2 | Unchanged |
| `event_delivered` | dispatcher | Information | `function`, `busEventId`, `eventId`, `detailType`, `correlationId`, `attempt`, `durationMs` | The handler resolved |
| `event_delivery_failed` | dispatcher | Warning | as above, plus `errorCode` | The handler threw or timed out |
| `event_retry_scheduled` | dispatcher | Information | `function`, `eventId`, `attempt`, `delayMs` | A retry is waiting |
| `event_dead_lettered` | dispatcher | Warning | `function`, `eventId`, `detailType`, `correlationId`, `errorCode` | Retries ran out and the message was sent |
| `dead_letter_send_failed` | dispatcher, consumer | Error | `function`, `eventId`, `errorCode` | `SendMessage` failed |
| `event_processed` | consumer | Information | `consumer`, `eventId`, `detailType`, `correlationId`, `outcome` = `applied` \| `stale` \| `duplicate` \| `republished`, `published` (count) | Every handled event |
| `event_rejected` | consumer | Warning | `consumer`, `eventId` (when readable), `detailType`, `reason` (a schema path, never a value) | Envelope or schema check failed. Dead-lettered without retries |
| `consumer_conflict_retry` | consumer | Information | `consumer`, `eventId`, `attempt` | A transaction was cancelled by a concurrent change |
| `event_publish_failed` | consumer | Warning | `consumer`, `eventId`, `outgoingEventId`, `errorCode` | `PutEvents` failed. The handler throws |
| `streak_read_failed` | tracking | Warning | `kind` = `timeout` \| `unreachable` \| `missing_table` \| `error` | A streak read ended in `503` |

Consumer entries also carry `traceId` and `spanId` when known.

## 10. Configuration settings (`ConfigurationSetting`)

These extend slice 4's data model section 7.

| `name` | `consumer` | `secret` | `localSource` | `awsSource` | `required` |
|---|---|---|---|---|---|
| `Streaks__TableName` | tracking | no | default | default | no (default `tracking-streaks`). Validated non-empty |
| `Streaks__ServiceUrl` | tracking | no | Compose env (`http://dynamodb-local:8000`) | **unset** | no. When set: an absolute `http(s)` URL, and placeholder credentials are used (research R9) |
| `Streaks__TimeoutMs` | tracking | no | Compose env (`5000`: DynamoDB Local can pause under load) | default | no (default `2000`, range 200–10000) |
| `EVENT_BUS_NAME` | dispatcher (hosted functions) | no | Compose env (`teampulse`) | Lambda env (CDK) | yes |
| `STREAK_PROCESSOR_TABLE_NAME` | streak-processor | no | Compose env (`tracking-streaks`) | Lambda env | yes |
| `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL` | streak-processor, dispatcher | no | Compose env (`http://elasticmq:9324/000000000000/streak-processor-dlq`) | Lambda env | yes |
| `AWS_REGION` | dispatcher | no | Compose env (`us-east-1`) | set by Lambda | yes |
| `AWS_ENDPOINT_URL_DYNAMODB`, `AWS_ENDPOINT_URL_SQS`, `AWS_ENDPOINT_URL_EVENTBRIDGE` | dispatcher | no | Compose env (`http://dynamodb-local:8000`, `http://elasticmq:9324`, `http://127.0.0.1:8080`) | **unset** | no |
| `AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY` | dispatcher | no (placeholders) | Compose env (`local`, `local`) | **unset** (the function role) | no |
| `DELIVERY_RETRY_ATTEMPTS` | dispatcher | no | default | n/a (async invoke config) | no (default `2`, range 0–5) |
| `DELIVERY_RETRY_BASE_DELAY_MS` | dispatcher | no | default | n/a | no (default `2000`, range 100–60000) |
| `INVOKE_TIMEOUT_MS` | dispatcher | no | default | n/a (function timeout, 10 s) | no (default `10000`, range 1000–60000) |
| `MAX_CONCURRENT_INVOCATIONS` | dispatcher | no | default | n/a (reserved concurrency, slice 9) | no (default `10`, range 1–100). Deliveries beyond it wait for a slot; the timeout starts when one runs (research R17) |
| `LOCAL_TABLES_FILE` | dispatcher | no | default (`/app/infra/local/dynamodb/tables.json`) | n/a | no |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | dispatcher | no | Compose env (`http://otel-collector:4318`) | n/a | no. Unset → no export |

The dispatcher exits with code 1 when a required setting is missing or invalid, or when a Lambda
target in the routing file has no handler. The message names the setting, never its value.

No new secrets.

## 11. App state (`AppStreakState`)

These extend slice 4's data model section 9. Each page still owns its state as runes.
- **Dashboard and `/habits`:**
  - `streaks`: `$state<Map<habitId, Streak>>`, loaded once with `loadStreaks(localToday())` (every
    page of `listStreaks`).
  - `streaksState`: `$state<'loading' | 'ready' | 'unavailable'>`.
  - A card's display is `streaks.get(habit.id)`, or 0 and 0 ("no streak yet") when the habit is
    absent.
- **`/habits/[habitId]`:** `streak`: `$state<Streak | null>` from `getStreak`, with the same three
  states.
- **After a log (dashboard, habit page):** `watchStreak(habitId, previous, today, { signal })`
  re-reads every 1 s for up to 10 s and updates the map entry or `streak` when the values change
  (clarification Q4). An `AbortController` per habit cancels the previous watch when the member
  logs the same habit again, or leaves the page.
