# Contract: event-dispatcher local inspection endpoint

An addition to the local event-dispatcher
([PutEvents contract](../../001-platform-foundation/contracts/event-dispatcher-putevents.md)).
It exists only in the local stand-in. EventBridge has no equivalent, and no service calls it. The
smoke checks use it to see exactly what the bus received (research R17).

## `GET /_local/events`

- **Reachable from:** the Compose network only, at `http://event-dispatcher:8080/_local/events`.
  The gateway doesn't route to the dispatcher, and the dispatcher publishes no port.
- **Authentication:** none, like the dispatcher's `PutEvents` endpoint.

**Query parameters** (all optional):

| Name | Rule |
|---|---|
| `correlationId` | Only events whose envelope `correlationId` equals this value |
| `detailType` | Only events with this `DetailType` |
| `limit` | 1–500, default 100 |

**Response `200`** (`application/json`):

```json
{
  "events": [
    {
      "receivedAt": "2026-11-28T10:15:00.123Z",
      "eventBusEventId": "8c1d…",
      "source": "teampulse.tracking",
      "detailType": "ActivityLogged",
      "rules": [],
      "detail": { "eventId": "…", "schemaVersion": 1, "occurredAt": "…", "correlationId": "…", "traceparent": "…", "data": { } }
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `receivedAt` | When the dispatcher accepted the entry |
| `eventBusEventId` | The `EventId` the dispatcher returned to the publisher. It's the bus's own ID, not the envelope's `eventId` |
| `source`, `detailType` | As sent |
| `rules` | Names of the routing rules the event matched. Empty in this slice |
| `detail` | The parsed `Detail` exactly as received |

**Response `400`:** an unknown parameter value, for example `limit=0`, with
`{ "message": "…" }`.

**Rules:**
- **Contents:** only accepted entries are kept. Rejected entries are still only logged as
  `event_rejected`.
- **Storage:** an in-memory ring buffer of the newest 500 accepted entries. It's lost when the
  dispatcher restarts. It holds no habit names, because events never carry them (constitution
  Principle I).
- **Order:** newest first.
- **Side effects:** reading the buffer changes nothing.
