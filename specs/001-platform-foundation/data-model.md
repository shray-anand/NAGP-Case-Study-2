# Data Model: Platform Foundation

This slice stores no business data. Its "entities" are the shapes that every component agrees on:
- token claims
- correlation context
- errors
- log entries
- events
- routing rules
- design tokens
- configuration
- local secrets
- health

Tasks cite fields as `<Entity>.<field>`, using the entity names in the section headings.
The machine-readable versions live in the canonical contract files listed in
[contracts/README.md](contracts/README.md).

## 1. Access token claims (`AccessTokenClaims`)

A token is validated by every service with a public route. Identity issues tokens from slice 3.

**Header:** `alg` MUST be `RS256`. Any other value is rejected, including `none` and `HS256`.

| Claim | Type | Required | Rule |
|---|---|---|---|
| `sub` | string | yes | The user's opaque ID. Not empty |
| `role` | `employee` \| `manager` \| `admin` | yes | Exactly one value |
| `team_id` | string | yes | Opaque team ID. Not empty |
| `managed_team_id` | string | only when `role = manager` | Ignored for other roles |
| `iss` | string | yes | Equals `Auth__Issuer` |
| `aud` | string | yes | Contains `Auth__Audience` |
| `exp` | NumericDate | yes | Accepted until 60 seconds after `exp` (clock tolerance) |
| `nbf` | NumericDate | no | If present, accepted from 60 seconds before `nbf` |

**Caller context** is what an endpoint can read after validation: `UserId`, `Role`, `TeamId` and
`ManagedTeamId`.

**Rejection reasons** are logged as the `reason` field of the `auth_failed` event (FR-014):

| Reason | Cause |
|---|---|
| `missing_token` | No `Authorization: Bearer` header |
| `malformed` | The token can't be parsed |
| `invalid_algorithm` | `alg` in the token header isn't `RS256`, including `none` and HS256. Checked from the header before any other reason |
| `invalid_signature` | The signature doesn't verify against the configured public key |
| `invalid_issuer` | `iss` doesn't match |
| `invalid_audience` | `aud` doesn't match |
| `expired` | Past `exp` plus the clock tolerance |
| `not_yet_valid` | Before `nbf` minus the clock tolerance |
| `missing_claim` | A required claim is absent or empty |

A valid token whose role the endpoint doesn't allow is a **403**, not an authentication failure.

## 2. Correlation context (`CorrelationContext`)

| Field | Format | Source |
|---|---|---|
| `correlationId` | `^[A-Za-z0-9._-]{1,64}$` | The inbound `X-Correlation-ID` header if it matches. Otherwise a new 32-character lowercase hex value |
| `traceparent` | W3C trace context | Inbound header, or a new trace |

**Lifecycle:**
1. **Where it's created:**
   - Locally, the gateway assigns or keeps the correlation ID.
   - In AWS, the ALB doesn't do this, so the first service assigns it.

   The rule is the same in both places.
2. **Response:** every response carries `X-Correlation-ID`, including errors the gateway
   generates itself. The response holds exactly one copy of the header.
3. **Outgoing calls:** the ID is copied onto outgoing HTTP calls.
4. **Logs:** it appears in every log entry (section 4).
5. **Events:** it is copied into every event envelope (section 5).

## 3. Standard error (`StandardError`)

Every error response uses RFC 9457 problem details with media type `application/problem+json`. The
schema is `Problem` in each OpenAPI contract.

| Field | Required | Notes |
|---|---|---|
| `type` | yes | URI reference for the problem type |
| `title` | yes | A short, fixed summary of the status |
| `status` | yes | HTTP status code |
| `detail` | no | Safe, user-facing text. Never a stack trace, SQL or an internal message |
| `instance` | no | Request path |
| `correlationId` | yes | Same value as the `X-Correlation-ID` header |
| `traceId` | no | W3C trace ID, when a trace exists |

| Status | When | Produced by |
|---|---|---|
| 401 | Missing or invalid token | Service |
| 403 | Valid token, role not allowed | Service |
| 404 | No endpoint matches, or an API path that no service owns | Service or gateway |
| 500 | Unhandled exception (the full exception is logged, not returned) | Service |
| 503 | Owning service unreachable | Gateway |

## 4. Log entry (`LogEntry`)

There is one JSON object per line on standard output. Services also export the same entries
to the telemetry pipeline when it's configured.

| Field | Always | Notes |
|---|---|---|
| `timestamp` | yes | ISO 8601, UTC |
| `level` | yes | `Trace` … `Critical` |
| `service` | yes | `identity`, `habit`, `tracking`, `challenge`, `insight`, `notification`, `gateway`, `event-dispatcher` |
| `category` | services and event-dispatcher | Logger category, or the dispatcher module |
| `message` | yes | Rendered message |
| `correlationId` | inside a request or event | |
| `traceId`, `spanId` | inside a trace | |
| `eventName` | for countable events | See the catalog below |
| `exception` | on errors | Type, message and stack. Logs only, never responses |
| other properties | as logged | Structured values from the message template |

**Gateway access log:** the gateway writes one entry per request with `timestamp`, `level`
(always `Information`), `service` (`gateway`), `message` (`request`), `correlationId` and
`traceId`, plus the request fields listed in `contracts/gateway-routing.md`. It has no
`category`.

**Event names** (used by CloudWatch metric filters later):

| `eventName` | Emitted by | Extra fields |
|---|---|---|
| `auth_failed` | Services | `reason` (section 1) |
| `unhandled_exception` | Services | `exception` |
| `event_routed` | event-dispatcher | `source`, `detailType`, `envelopeEventId`, `rules` |
| `event_unrouted` | event-dispatcher | `source`, `detailType`, `envelopeEventId` |
| `event_rejected` | event-dispatcher | `errorCode`, `source`, `detailType` |

**Never logged:**
- tokens, `Authorization` headers, passwords, keys or other secrets
- request or response bodies
- query strings
- event `data` payloads
- wellness details (Principle I)

## 5. Event envelope (`EventEnvelope`)

Every event's EventBridge `detail` is an envelope. The schema is
[`contracts/events/envelope.schema.json`](../../contracts/events/envelope.schema.json).

| Field | Type | Required | Rule |
|---|---|---|---|
| `eventId` | UUID string | yes | Unique per event. Consumers use it for idempotency |
| `schemaVersion` | integer ≥ 1 | yes | Version of the `data` schema |
| `occurredAt` | RFC 3339 date-time | yes | When the change was committed |
| `correlationId` | string | yes | Same format as section 2 |
| `traceparent` | W3C `traceparent` | no | Present when a trace was active |
| `data` | object | yes | Event-specific. IDs and categorical fields only. No free text |

**EventBridge mapping:**
- `Source = teampulse.<service>`
- `DetailType = <EventName>`
- `Detail` = the envelope as a JSON string
- `EventBusName = teampulse`

The per-event `data` schemas arrive with the slices that publish them.

## 6. Routing rule (`RoutingRule`)

The schema is [`contracts/events/routing.schema.json`](../../contracts/events/routing.schema.json),
and the rules themselves are in [`contracts/events/routing.json`](../../contracts/events/routing.json).
Both the event-dispatcher and the CDK app read them.

**File-level fields:** `$schema` (optional), `bus` (always `teampulse`) and `rules` (an array
of the rules below).

| Field | Rule |
|---|---|
| `name` | `^[a-z0-9-]{1,64}$`, unique within the file |
| `source` | `teampulse.<service>` |
| `detailType` | PascalCase event name |
| `targets` | 1–5 entries. Each is either `{ "type": "lambda", "function": … }` or `{ "type": "sqs", "queue": … }` |

**Matching:** an event matches a rule when `Source == source` and `DetailType == detailType`. Nothing
else is compared (D4).

**Loading:**
- The file is validated against the schema at startup, and rule names are checked for
  uniqueness.
- If either check fails, the dispatcher refuses to start.

This slice ships with `rules: []`.

## 7. Publish request and result (event-dispatcher) (`PublishEntry`)

This is a subset of EventBridge `PutEvents`. The full interface is in
[contracts/event-dispatcher-putevents.md](contracts/event-dispatcher-putevents.md).

**Request:** `Entries` holds 1–10 items. Each item (a `PublishEntry`) has `Source`, `DetailType` and `Detail`, plus
optional `EventBusName`, `Time` and `Resources`.

**Result:**
- `FailedEntryCount`.
- `Entries`, in request order. Each is either `{ EventId }` or `{ ErrorCode, ErrorMessage }`.

**Entry errors:**

| `ErrorCode` | Cause |
|---|---|
| `InvalidArgument` | Missing or empty `Source`, `DetailType` or `Detail`, a field too long, or an unknown bus name |
| `MalformedDetail` | `Detail` isn't a JSON object |
| `EntryTooLarge` | The entry is over 256 KB |

A request with no entries or more than 10 entries is rejected as a whole with
`ValidationException`.

## 8. Design token (`DesignToken`)

- **Source:** tokens are CSS custom properties defined once in
  `frontend/ui-components/src/tokens/tokens.css`, on `:root`.
- **Name pattern:** `--tp-<category>-<name>`.

This table is the complete token list.

| Category | Tokens |
|---|---|
| `color` | `--tp-color-surface`, `--tp-color-surface-raised`, `--tp-color-text`, `--tp-color-text-muted`, `--tp-color-primary`, `--tp-color-on-primary`, `--tp-color-success`, `--tp-color-danger`, `--tp-color-border` |
| `font` | `--tp-font-family-base`, `--tp-font-size-sm` / `-md` / `-lg` / `-xl`, `--tp-font-weight-regular` / `-bold`, `--tp-font-line-height-base` |
| `space` | `--tp-space-1` … `--tp-space-8`, on a 4 px scale |
| `size` | `--tp-size-ring-sm`, `--tp-size-ring-md`, `--tp-size-ring-lg` (ring diameters), `--tp-size-ring-stroke` (arc width) |
| `radius` | `--tp-radius-sm`, `--tp-radius-md`, `--tp-radius-full` |
| `elevation` | `--tp-elevation-1`, `--tp-elevation-2` |

**Token roles:** every colour token has exactly one role.

| Role | Tokens | Rule |
|---|---|---|
| **Text** | `--tp-color-text`, `--tp-color-text-muted`, `--tp-color-on-primary`, `--tp-color-danger` | May colour text. Each pair below MUST reach at least 4.5:1 (FR-034) |
| **Graphic** | `--tp-color-primary`, `--tp-color-success` | Fills, strokes and accents, such as the progress ring's arc. Never text. Each pair below MUST reach at least 3:1 (WCAG 1.4.11) |
| **Background** | `--tp-color-surface`, `--tp-color-surface-raised` | Backgrounds only |
| **Decorative** | `--tp-color-border` | Borders and dividers. No contrast requirement |

**Contrast pairs:** one unit test checks every pair.

| Token | Backgrounds | Minimum |
|---|---|---|
| `--tp-color-text` | `--tp-color-surface`, `--tp-color-surface-raised` | 4.5:1 |
| `--tp-color-text-muted` | `--tp-color-surface`, `--tp-color-surface-raised` | 4.5:1 |
| `--tp-color-on-primary` | `--tp-color-primary` | 4.5:1 |
| `--tp-color-danger` | `--tp-color-surface` | 4.5:1 |
| `--tp-color-primary` | `--tp-color-surface` | 3:1 |
| `--tp-color-success` | `--tp-color-surface` | 3:1 |

The progress ring's percentage text uses `--tp-color-text`.

## 9. Configuration settings (`ConfigurationSetting`)

Configuration follows these rules:
- **Environment only:** configuration comes from environment variables. Locally, secrets are
  also read as files: each file name is the setting name, through the .NET key-per-file
  provider.
- **Code constants:** a service's own name and path prefix are constants in its code, not
  configuration.
- **Example file:** `.env.example` names every setting below. Secret settings appear only as
  comments saying they are generated. Non-secret settings show their defaults.

| `name` | `consumer` | `secret` | `localSource` | `awsSource` | `required` |
|---|---|---|---|---|---|
| `GATEWAY_PORT` | Compose | no | `.env` (default `8080`) | – | no |
| `GRAFANA_PORT` | Compose | no | `.env` (default `3000`) | – | no |
| `LOG_LEVEL` | Compose (sets `Logging__LogLevel__Default` for every service) | no | `.env` (default `Information`) | – | no |
| `Auth__Issuer` | services with a public route | no | Compose env (`teampulse-identity`) | ECS env | yes |
| `Auth__Audience` | services with a public route | no | Compose env (`teampulse-api`) | ECS env | yes |
| `Auth__PublicKeyPem` | services with a public route | no | generated file | ECS env | yes |
| `Auth__PrivateKeyPem` | identity | **yes** | generated file | Secrets Manager | from slice 3 |
| `Database__Password` | identity, habit, tracking, challenge | **yes** | generated file | Secrets Manager | from the owning slice |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | services | no | Compose env (`http://otel-collector:4317`) | unset | no |
| `Logging__LogLevel__Default` | services | no | Compose env from `LOG_LEVEL` | ECS env | no (default `Information`) |
| `ROUTING_FILE` | event-dispatcher | no | image default | – | no |

If `Auth__Issuer`, `Auth__Audience` or `Auth__PublicKeyPem` is missing or invalid, the service
exits at startup. The log names the setting and never its value (FR-021). The public key must
parse as an RSA key of at least 2048 bits.

## 10. Local secret set (`LocalSecretSet`)

The `secrets-init` container generates the secrets on first start and keeps them in the
`secrets-master` volume.

**All-or-nothing generation:**
1. It writes everything into `/master/.staging-<random>/`.
2. It renames the staging folder to `/master/current/` in one step.
3. If `/master/current/` already exists, it reuses the folder unchanged.

A partial `.staging-*` folder from an interrupted run is deleted on the next start.

**Distribution:** on every start, `secrets-init` copies each consumer's files from
`/master/current/<consumer>/` into that consumer's own volume, then writes its done-file. Each
consumer mounts only its own volume, read-only, at `/run/secrets/teampulse`.

| Consumer volume | Files | Mounted into |
|---|---|---|
| `secrets-postgres` | `superuser_password`, plus `<service>_db_password` for identity, habit, tracking and challenge | postgres, and the smoke check |
| `secrets-identity` | `Auth__PrivateKeyPem`, `Auth__PublicKeyPem`, `Database__Password` | identity |
| `secrets-habit`, `secrets-tracking`, `secrets-challenge` | `Auth__PublicKeyPem`, `Database__Password` | that service |
| `secrets-insight` | `Auth__PublicKeyPem` | insight |

**Contents:**
- **Passwords:** 32 random bytes each, base64url-encoded.
- **JWT key pair:** RSA 2048, PEM.
- **Permissions:** files are `0444` inside folders that only their consumer mounts.

**Reset:** `docker compose down -v` removes the volume, so the next start generates a fresh set.

## 11. Health (`Health`)

| Component | Health signal | Used by |
|---|---|---|
| Six services | `GET /health` on port 8080. Process liveness only, no token | Compose healthcheck, ALB target group |
| gateway | `GET /healthz` (served by nginx itself) | Compose healthcheck |
| event-dispatcher | `GET /health` | Compose healthcheck |
| postgres | `pg_isready` | Compose healthcheck |
| dynamodb-local, elasticmq, otel-collector, jaeger, loki, grafana | Their own readiness endpoints (see research R9) | Compose healthcheck where the image has a client, otherwise the smoke check |
| secrets-init | Done-file exists, after generating and copying | Healthcheck. Consumers wait for `service_healthy` |
