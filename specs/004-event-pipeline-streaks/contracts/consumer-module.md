# Contract: the shared consumer module (`@teampulse/lambda-shared`)

The module every event consumer uses: `streak-processor` now, and `challenge-processor` and
`analytics-aggregator` in slices 6 and 7 (FR-008 to FR-011, research R4, R5, R11). It lives in
`backend/lambdas/shared/` and is imported by package name.

## `createConsumer(definition)`

```ts
import { createConsumer } from '@teampulse/lambda-shared';

export const handler = createConsumer({
  name: 'streak-processor',
  accepts: [{ source: 'teampulse.tracking', detailType: 'ActivityLogged', schemaVersion: 1, schema: activityLoggedSchema }],
  publishes: [{ source: 'teampulse.tracking', detailType: 'StreakUpdated', schemaVersion: 1, schema: streakUpdatedSchema }],
  process: async (event, ctx) => ({ writes: [/* TransactWriteItem */], publish: [/* OutgoingEvent */], outcome: 'applied' }),
});
```

| Member | Meaning |
|---|---|
| `name` | The function name. Prefixes the settings (`STREAK_PROCESSOR_TABLE_NAME`, `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL`). Used in log entries and the processed-event key |
| `accepts` | The `source`, `detailType` and `schemaVersion` this consumer handles, and the JSON schema for `data` (imported from `contracts/events/`). Anything else is an `InvalidEvent` |
| `publishes` | The events this consumer may publish, with their schemas. Each outgoing event must match one, or the handler rejects |
| `process(event, ctx)` | Called only for a valid event not yet processed. `event` is the typed envelope plus `source` and `detailType`. `ctx` gives the DynamoDB document client, the table name, the logger and `now()`. It returns the writes to commit, the events to publish and the `outcome` (`applied` or `stale`). It must not write or publish anything itself |

**`OutgoingEvent`:** `{ source, detailType, schemaVersion, data }`. The module builds the envelope
(`eventId`, `occurredAt`, the incoming `correlationId`, `traceparent`) and validates `data`
against the event's schema before committing. An invalid outgoing event is a bug: the handler
throws.

## What the returned handler does

1. Check the event: the EventBridge shape, `envelope.schema.json`, an accepted triple, and `data`
   against its schema. On any failure, `SendMessage` to the dead-letter queue with
   `ErrorCode: InvalidEvent`, log `event_rejected`, and **resolve**.
2. Get `PROCESSED#<name>#<eventId>`. If it exists, publish its unsent `outgoing` envelopes (if
   any), set `sentAt`, log `event_processed` (`duplicate` or `republished`), and resolve.
3. Call `process`. Commit `writes` plus the processed-event record (data model section 3) in one
   `TransactWriteItems`. The record's condition is `attribute_not_exists(pk)`.
   - **Cancelled by the record's condition:** another copy won. Go to step 2.
   - **Cancelled by one of the consumer's conditions:** log `consumer_conflict_retry` and repeat
     step 3, at most 3 attempts in all. Then **reject**.
4. `PutEvents` for the outgoing envelopes. If any entry fails, log `event_publish_failed` and
   **reject**, so the platform retries and step 2 republishes. Otherwise set `sentAt` and log
   `event_processed`.

Any other error rejects. The platform retries, then dead-letters ([dispatcher-delivery.md](dispatcher-delivery.md)).

## Other exports

| Export | Use |
|---|---|
| `createLogger(consumer)` | The JSON logger described in data model section 9. `setLogSink(sink)` lets the host (the dispatcher) or a test capture entries |
| `parseTraceparent(value)` | `{ traceId, spanId, flags }` or `undefined` |
| `ProcessedEventKey`, `processedEventItem(...)` | The section 3 item builders, exported for the consumers' tests |

## Rules for consumers

- Read only your own table (Principle II, D9). Call no service.
- Put every state change in `writes`, each with a condition that detects a concurrent change, for
  example a `version` check.
- Never log event `data` values, streak values, statuses or activity types (data model section 9).
