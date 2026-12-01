# Contract: Local delivery, retries and dead letters (`event-dispatcher`)

The local stand-in for EventBridge rule targets and Lambda's asynchronous invocation (research
R2, R3, R16). The `PutEvents` contract from slice 2 and `GET /_local/events` from slice 4 are
unchanged, except that an accepted entry is now also delivered to its targets.

## Invocation

For each accepted entry, and each target of each rule it matches (data model section 6), the
dispatcher calls the target function's handler **after** answering `PutEvents`, with this event:

```json
{
  "version": "0",
  "id": "<the EventId returned to the publisher>",
  "detail-type": "ActivityLogged",
  "source": "teampulse.tracking",
  "account": "000000000000",
  "time": "2026-11-30T09:15:02Z",
  "region": "us-east-1",
  "resources": [],
  "detail": { "eventId": "…", "schemaVersion": 1, "occurredAt": "…", "correlationId": "…", "traceparent": "…", "data": { } }
}
```

- `detail` is the parsed `Detail` string, unchanged.
- The second argument is a minimal Lambda context: `functionName`, `awsRequestId` (a new UUID per
  attempt) and `getRemainingTimeInMillis()`.
- A handler **succeeds** when its promise resolves. It **fails** when the promise rejects, or when
  it hasn't settled after `INVOKE_TIMEOUT_MS`.
- Deliveries are independent. `PutEvents` never waits for any. At most `MAX_CONCURRENT_INVOCATIONS` (default 10) handlers run at once, as a Lambda function's reserved concurrency would allow. A delivery beyond that waits for a free slot, and its `INVOKE_TIMEOUT_MS` starts only when it runs.

## Retries and dead-lettering

| After attempt | Outcome |
|---|---|
| Success | `event_delivered`. Done |
| Failure, attempts left | `event_delivery_failed`, then `event_retry_scheduled`. The next attempt runs after `DELIVERY_RETRY_BASE_DELAY_MS × 2^(attempt−1)` |
| Failure, none left | `event_dead_lettered`. One SQS `SendMessage` to the URL in `<FUNCTION>_DEAD_LETTER_QUEUE_URL` (the function name in upper snake case) |

Total attempts are `1 + DELIVERY_RETRY_ATTEMPTS`. With the defaults (2 retries, a 2 s base) an
event that keeps failing is dead-lettered about 6 s after its first attempt, plus handler time.

**Dead-letter message:**
- **Body:** the invocation event above, as JSON.
- **Message attributes:** `RequestID`, `ErrorCode` and `ErrorMessage`. Their values are in the
  data model, section 7.

The consumer module sends `InvalidEvent` messages to the same queue in the same format.

## Startup

1. Read and validate the routing file (as slice 2). Every Lambda target must have a registered
   handler in `src/functions.ts`, and every such function needs its
   `<FUNCTION>_DEAD_LETTER_QUEUE_URL`. Otherwise the dispatcher exits with code 1.
2. Register the telemetry providers when `OTEL_EXPORTER_OTLP_ENDPOINT` is set.
3. Create the tables in `LOCAL_TABLES_FILE` that don't exist yet, and turn on their TTL
   attribute. Retry for up to 60 s while DynamoDB Local is unreachable.
4. Listen. `/health` answers `200` only after steps 1 to 3.

## `GET /_local/dead-letters`

Local only and read-only, like `GET /_local/events`. It is reachable only inside the Compose
network. Reading removes nothing.

**Query parameters:**

| Name | Rule |
|---|---|
| `function` | Required. A function with a registered handler, for example `streak-processor` |
| `limit` | Optional. Integer 1–100, default 100 |

**200 response:**

```json
{
  "function": "streak-processor",
  "count": 1,
  "messages": [
    {
      "messageId": "…",
      "sentAt": "2026-11-30T09:15:09.120Z",
      "errorCode": "InvalidEvent",
      "errorMessage": "/data must have required property 'habitId'",
      "eventId": "…",
      "source": "teampulse.tracking",
      "detailType": "ActivityLogged",
      "correlationId": "smoke-streaks-…",
      "event": { "version": "0", "id": "…", "detail-type": "ActivityLogged", "source": "teampulse.tracking", "detail": { } }
    }
  ]
}
```

- `count` is the number of distinct messages seen.
- `eventId` and `correlationId` are read from `event.detail`, and are `null` when it doesn't have
  them.
- Messages come oldest first, by `sentAt`.

**Errors:**
- `400 { "message": "…" }` for a missing or unknown `function`, or an invalid `limit`.
- `503 { "message": "…" }` when ElasticMQ can't be reached.

**Operator use:**

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/dead-letters?function=streak-processor').then(r=>r.text()).then(console.log)"
```

In AWS, the same messages are in the `streak-processor-dlq` queue, in the SQS console or via
`aws sqs receive-message --attribute-names All --message-attribute-names All`.
