# Contract: Local Gateway

The gateway is the only local entry point, published on `127.0.0.1:${GATEWAY_PORT:-8080}`. It
mirrors the CloudFront and ALB routing in system design section 4.1.

## Routes

| Path | Target | Notes |
|---|---|---|
| `/api/identity/*` | `identity:8080` | Path forwarded unchanged (FR-022) |
| `/api/habits/*` | `habit:8080` | |
| `/api/tracking/*` | `tracking:8080` | |
| `/api/challenges/*` | `challenge:8080` | |
| `/api/insights/*` | `insight:8080` | |
| `/api/*` (anything else) | the gateway itself | `404` problem details |
| `/healthz` | the gateway itself | `200 ok`. For the Compose healthcheck only |
| `/*` (everything else) | static web build | Existing file, otherwise `200.html` (the SPA fallback page from SvelteKit) |

Notification and the event-dispatcher are not routed.

## Behaviour

- **Name resolution:** upstream names are resolved at request time through Docker's DNS, so the
  gateway starts and keeps serving when a service is down.
- **Service unreachable:** returns `503` with `application/problem+json`, `title: Service
  Unavailable`, and the request's `correlationId`. Other prefixes are unaffected (FR-011).
- **Correlation IDs:**
  - An inbound `X-Correlation-ID` that matches `^[A-Za-z0-9._-]{1,64}$` is kept. Otherwise
    the gateway generates one (a 32-character hex request ID).
  - The ID is forwarded to the service.
  - The service's copy of the header is hidden and the gateway sets it once, so every response
    carries exactly one `X-Correlation-ID`, including errors the gateway produces itself.
- **Tracing:** the gateway starts or continues a W3C trace, forwards `traceparent`, and exports
  its span to the telemetry collector.
- **Access log:**
  - One JSON line per request, written to stdout and sent to the collector over syslog.
  - Fields: `timestamp`, `level: Information`, `service: gateway`, `message: request`,
    `method`, `path` (without the query string), `status`, `upstreamStatus`, `durationMs`,
    `correlationId`, `traceId`.
- **Headers forwarded:** `Authorization`, `X-Correlation-ID`, `traceparent`, `tracestate`,
  `X-Forwarded-For`, `X-Forwarded-Proto`.
- **Static files:** hashed assets are cached for 1 year. `200.html` is not cached.
