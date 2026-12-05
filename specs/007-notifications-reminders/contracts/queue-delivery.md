# Contract: Queue targets, the schedule and the local run (`event-dispatcher`)

The local stand-in for EventBridge's SQS targets and for the scheduled rule that sends
`ReminderDue` (research R10 to R12). Slice 2's `PutEvents`, slice 4's `GET /_local/events` and
slice 5's Lambda delivery are unchanged
([dispatcher-delivery.md](../../004-event-pipeline-streaks/contracts/dispatcher-delivery.md)).

## Forwarding to a queue target

For each accepted entry, and each `sqs` target of each rule it matches, the dispatcher sends one
SQS message **after** answering `PutEvents`, independently of every Lambda delivery:

- **Queue URL:** `<QUEUE>_QUEUE_URL`, the queue name in upper snake case (`NOTIFICATION_QUEUE_URL`).
- **Body:** the same EventBridge event a Lambda target receives (`version`, `id` = the `EventId`
  returned to the publisher, `detail-type`, `source`, `account`, `time`, `region`, `resources`,
  `detail` unchanged), as JSON. This is what EventBridge writes to an SQS target.
- **No message attributes.**
- **Failures:** retried after `DELIVERY_RETRY_BASE_DELAY_MS × 2^(attempt−1)`, `1 +
  DELIVERY_RETRY_ATTEMPTS` attempts in all, then `event_forward_failed` with `final: true`. The event
  is then lost locally (EventBridge retries for 24 hours; a local-only limitation, as for pending
  retries).

## The schedule

At startup the dispatcher reads `SCHEDULES_FILE` (default `/app/contracts/events/schedules.json`),
validates it against `schedules.schema.json`, checks that names are unique and that every target
queue has its `<QUEUE>_QUEUE_URL`, and applies `SCHEDULE_<NAME>_EXPRESSION` overrides (the name in
upper snake case). Any problem stops startup with exit code 1, like a routing problem.

Unless `SCHEDULES_ENABLED=false`, each schedule fires daily at its expression's UTC minute and hour.
Each firing sends one message to the target queue:

```json
{
  "version": "0",
  "id": "<new UUID>",
  "detail-type": "ReminderDue",
  "source": "teampulse.scheduler",
  "account": "000000000000",
  "time": "2026-12-04T17:00:00Z",
  "region": "us-east-1",
  "resources": [],
  "detail": {
    "eventId": "<the same UUID>",
    "schemaVersion": 1,
    "occurredAt": "2026-12-04T17:00:00Z",
    "correlationId": "<the same UUID>",
    "data": { "scheduledAt": "2026-12-04T17:00:00Z" }
  }
}
```

`time`, `occurredAt` and `scheduledAt` are the scheduled minute, not the moment the timer ran. This
is the message the AWS input transformer writes (research R10). The firing is logged as
`schedule_fired` with `trigger: timer`. A failed send is retried as above.

## `POST /_local/schedules/{name}/run`

Local only, reachable only inside the Compose network. Sends the schedule's message now, for a
chosen day. There is no AWS equivalent; in AWS an operator would put the same message on the queue
with the SQS console or CLI.

**Query parameters:**

| Name | Rule |
|---|---|
| `date` | Required. `YYYY-MM-DD`. `scheduledAt` becomes that day at the schedule's UTC time |
| `correlationId` | Optional. Matches `^[A-Za-z0-9._-]{1,64}$`. Default: the new UUID |

**202 response:**

```json
{
  "schedule": "reminder-due-daily",
  "queue": "notification",
  "eventId": "…",
  "correlationId": "smoke-notifications-…",
  "scheduledAt": "2026-12-06T17:00:00Z"
}
```

Logged as `schedule_fired` with `trigger: local-run`. Works when `SCHEDULES_ENABLED=false`.

**Errors:** `404 { "message": "…" }` for an unknown schedule; `400` for a missing or invalid `date`
or `correlationId`; `503` when the queue can't be reached (nothing is retried).

**Operator use:**

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/schedules/reminder-due-daily/run?date=$(date -u +%F)',{method:'POST'}).then(r=>r.text()).then(console.log)"
```

## `GET /_local/dead-letters?queue=notification`

As slice 5's listing, with `queue` in place of `function`:

| Name | Rule |
|---|---|
| `function` | A function with a registered handler (as before) |
| `queue` | `notification`, when `NOTIFICATION_DEAD_LETTER_QUEUE_URL` is set |
| `limit` | Optional. Integer 1–100, default 100 |

Exactly one of `function` and `queue`; otherwise `400`. The response's first member is `queue`
instead of `function`. A message moved by redrive has `errorCode` and `errorMessage` `null`.

## Startup, in order

1. Settings, the routing file and its Lambda targets (as before), **then** its queue targets and
   the schedules file. A queue target without `<QUEUE>_QUEUE_URL` stops startup.
2. Telemetry. 3. Local tables. 4. Arm the schedule timers. 5. Listen.
