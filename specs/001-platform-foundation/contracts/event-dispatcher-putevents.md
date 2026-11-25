# Contract: Event Dispatcher (`PutEvents` subset)

**What it is:** the local stand-in for the `teampulse` EventBridge bus (D4). It speaks the
EventBridge wire protocol, so the unchanged AWS SDKs can publish to it. Services point their
EventBridge client at `http://event-dispatcher:8080`, and dummy local credentials are used:
the dispatcher doesn't verify signatures.

**Reachability:** inside the Compose network only. It isn't published to the host.

## `POST /` (PutEvents)

**Request:**
- Headers: `X-Amz-Target: AWSEvents.PutEvents` and
  `Content-Type: application/x-amz-json-1.1`.
- Body:

```json
{
  "Entries": [
    {
      "Source": "teampulse.tracking",
      "DetailType": "ActivityLogged",
      "Detail": "{\"eventId\":\"…\",\"schemaVersion\":1,\"occurredAt\":\"…\",\"correlationId\":\"…\",\"data\":{}}",
      "EventBusName": "teampulse"
    }
  ]
}
```

**Entry rules:**

| Field | Rule | `ErrorCode` on failure |
|---|---|---|
| `Source` | Required, 1–256 characters | `InvalidArgument` |
| `DetailType` | Required, 1–128 characters | `InvalidArgument` |
| `Detail` | Required. A JSON object, as a string | `MalformedDetail` |
| `EventBusName` | Optional. If present, must be `teampulse` or a bus ARN ending in `:event-bus/teampulse` | `InvalidArgument` |
| `Time`, `Resources` | Optional and ignored | – |
| The whole entry | At most 256 KB | `EntryTooLarge` |

**Response `200`:**

```json
{
  "FailedEntryCount": 1,
  "Entries": [
    { "EventId": "5f0c…" },
    { "ErrorCode": "MalformedDetail", "ErrorMessage": "Detail is not a JSON object." }
  ]
}
```

- `Entries` keeps the request order.
- Each accepted entry gets a new UUID as its `EventId`. This is the bus's ID, which is separate
  from the envelope's `eventId`.

**Request-level errors** are returned as `400` with the EventBridge JSON error shape
`{"__type": "...", "message": "..."}`:

| Condition | `__type` |
|---|---|
| No entries, or more than 10 | `ValidationException` |
| Body isn't JSON | `SerializationException` |
| Unknown `X-Amz-Target` | `UnknownOperationException` |

**Routing:**
- Each accepted entry is matched against [`contracts/events/routing.json`](../../../contracts/events/routing.json)
  on `Source` and `DetailType` only.
- In this slice the outcome is only logged, as an `event_routed` or `event_unrouted` log event
  (data model section 4). Nothing is delivered to consumers.
- The logs include envelope metadata (`eventId`, `correlationId`) when the detail contains an
  envelope, and never `data`.

## `GET /health`

Returns `200 {"status":"ok"}` once the routing file has loaded. If the routing file is invalid,
the process exits at startup with a message that lists the schema violations, so it never
reports healthy.
