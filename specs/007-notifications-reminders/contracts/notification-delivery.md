# Contract: The Notification worker's messages and entries

What the worker accepts from its queue, what it sets aside, and where and how each notification
is written (research R3, R4, R7, R9). Item formats and settings are in the
[data model](../data-model.md); the entry's canonical schema is
[`contracts/notifications/notification-entry.schema.json`](../../../contracts/notifications/notification-entry.schema.json).

## Accepted messages

A message body is accepted when all of these hold, checked in order:

1. It is a JSON object with string `source` and `detail-type` and an object `detail`.
2. `detail` satisfies `envelope.schema.json`.
3. `(source, detail-type, detail.schemaVersion)` is one of the nine accepted triples (all schema
   version 1): the eight routed events and `(teampulse.scheduler, ReminderDue)`.
4. `detail.data` satisfies that event's schema.

Anything else is a **never-retry failure**.

## Outcomes per message

| Outcome | When | What the worker does |
|---|---|---|
| Processed | The handler returns (`applied`, `unchanged`, `duplicate` or `stale`) | `DeleteMessage`; `event_processed` |
| Never-retry failure | Checks 1–4 fail | `SendMessage` to `Queue__DeadLetterUrl` (body unchanged; attributes `RequestID`, `ErrorCode: InvalidEvent`, `ErrorMessage`), then `DeleteMessage`; `event_rejected` |
| Retryable failure | The store is unavailable, the sink fails, another copy holds the claim, or anything unexpected | No delete. `ChangeMessageVisibility` to `min(2 × 2^(receiveCount−1), 60)` seconds; `event_processing_failed`. After the 5th receive the queue's redrive moves it to `notification-dlq` |

`ErrorMessage` names the check and the JSON path (for example `data: required property 'habitId'
is missing`) and never contains a value from the message.

While a handler runs, the worker extends the message's visibility by
`Queue__VisibilityTimeoutSeconds` every 20 seconds.

## Delivery guarantee

- Each `notificationId` (data model section 8) is written at most once per claim, and a claim
  completes at most once, so redelivered, republished or repeated events write nothing new.
- A notification is never lost once its causing message has been received: if the worker fails
  before confirming, the message comes back and the notification is written then.
- A worker crash between writing an entry and confirming it, or a lease that runs out while a slow
  copy is still writing, may produce a second identical entry (same `notificationId`). Operators
  can collapse such pairs by `notificationId`.

## Where entries are written

| | Local (`NotificationLog__Target=otlp`) | AWS (`NotificationLog__Target=cloudwatch`) |
|---|---|---|
| Channel | A dedicated OpenTelemetry logger provider, exported over OTLP to the collector, then Loki | `PutLogEvents` to `NotificationLog__LogGroupName` |
| Separation | Resource `service.name=notification`, `teampulse.log_stream=notifications`, indexed by Loki as the label `teampulse_log_stream="notifications"` | Its own log group, `/teampulse/notifications`, 7-day retention |
| Record | Body: the entry JSON. Attributes (structured metadata): `notificationId`, `kind`, `userId`, `correlationId`. Severity `Information` | Message: the entry JSON. Stream `notification/<task or host id>/<start time>` |
| Written means | `ForceFlush` returned within `NotificationLog__FlushTimeoutMs` | `PutLogEvents` succeeded |
| Not in | The worker's operational log stream | The worker's operational log group |

The worker's own operational logs (data model section 13) stay on stdout and its normal OTLP
export, under `service_name="notification"` without the `teampulse_log_stream` label.

## Who can read entries

Operators only (FR-023):
- No service, app page or role has any operation that returns an entry.
- **Locally:** Grafana and Loki, bound to the Compose network and `127.0.0.1`.
- **AWS (slice 9):** the dedicated log group. No task role or Lambda role is granted
  `logs:GetLogEvents`, `logs:FilterLogEvents` or Logs Insights on it; the worker's role can only
  create its stream and put events.

## Reading entries

**Grafana → Explore → Loki** (http://localhost:3000):

```logql
{teampulse_log_stream="notifications"}                                     # every entry
{teampulse_log_stream="notifications"} | userId="<member's id>"            # one member's
{teampulse_log_stream="notifications"} | kind="reminder" | json | about="2026-12-04"
{teampulse_log_stream="notifications"} | correlationId="<request's id>"     # caused by one request
```

**Loki's API** (the smoke checks):
`GET http://loki:3100/loki/api/v1/query_range?query=…` from inside the Compose network
(`infra/local/smoke/src/loki.ts`).

**CloudWatch Logs Insights** (AWS):

```text
fields @timestamp, kind, userId, notificationId, about
| filter userId = "<member's id>"
| sort @timestamp desc
```
