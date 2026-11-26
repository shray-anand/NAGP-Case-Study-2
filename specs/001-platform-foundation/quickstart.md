# Quickstart: Platform Foundation

These runnable checks prove that the slice works end to end. Each one names the requirement or
user story it covers. The README's setup section is the user-facing version of steps 1–3.

On **Windows PowerShell**, type `curl.exe` instead of `curl`, because `curl` is an alias there.

## Prerequisites

**Evaluators** need only:
- **Docker:** a current Docker Desktop, or Docker Engine with the Compose plugin (the
  `docker compose` command, not the old `docker-compose`). Docker Engine running inside WSL
  works too: run the commands from a WSL shell in the repository folder. Check with `docker version` and
  `docker compose version`. The minimum versions are in [research.md](research.md), R10.
- **Memory:** at least 4 GB available to Docker.
- **Ports:** `8080` and `3000` free on the host. To use other ports, set `GATEWAY_PORT` and
  `GRAFANA_PORT` in a `.env` file copied from `.env.example`.

**Developers** also need the .NET SDK pinned in `backend/global.json` and the Node.js version pinned in
`.nvmrc`.

## 1. Start everything (US1, FR-001, SC-001, SC-002)

```bash
git clone <repo> teampulse && cd teampulse
docker compose up -d --wait
```

**Expected:**
- The command returns after every component with a healthcheck reports `healthy`.
- `docker compose ps` lists every container with a healthcheck, including `secrets-init`, as
  `running (healthy)`. Containers whose images have no healthcheck client show `running`
  (research R9), and the smoke check covers them.
- `docker compose logs secrets-init` shows `generated new local secret set`.

## 2. Run the smoke check (FR-037, SC-002, SC-007)

```bash
docker compose run --rm smoke
```

**Expected:** every check prints `PASS` and the command exits with 0. The checks cover:
- each component's health endpoint, including the images without a healthcheck client
- each public service's API description through the gateway
- the SPA fallback for a deep link
- the gateway's `404` problem response (the `503` case needs a stopped service, so it's the
  manual check in step 5)
- the database isolation check (step 8)
- the dispatcher's mixed-batch check (step 10)

## 3. Open the app shell (US1-2, US4-3)

- **Home page:** open `http://localhost:8080`. The TeamPulse shell loads with its header,
  navigation area and landing page.
- **Deep link:** open `http://localhost:8080/does-not-exist` directly. The app loads and shows its
  not-found page.

## 4. Gateway routing and errors (FR-009 to FR-011, US3-1, US3-2)

```bash
curl -i http://localhost:8080/api/habits/openapi/v1.json
curl -i http://localhost:8080/api/unknown
curl -i -H "X-Correlation-ID: demo-123" http://localhost:8080/api/insights/openapi/v1.json
curl -i -H "X-Correlation-ID: bad id!" http://localhost:8080/api/insights/openapi/v1.json
```

**Expected:**
1. `200` with JSON. It has exactly one `X-Correlation-ID` header.
2. `404` with `Content-Type: application/problem+json` and a `correlationId` field.
3. The response header is `X-Correlation-ID: demo-123`.
4. A new 32-character hex correlation ID, because the one sent was malformed.

## 5. One service down (FR-011, edge case)

```bash
docker compose stop habit
curl -i http://localhost:8080/api/habits/openapi/v1.json
curl -i http://localhost:8080/api/insights/openapi/v1.json
docker compose start habit
```

**Expected:** the first call returns `503` problem details. The second still returns `200`.

## 6. Follow a request (US3-3, SC-003)

1. Run the `demo-123` request from step 4.
2. Open Grafana at `http://localhost:3000`, then **Explore → Loki**.
3. Query `{service_name=~".+"} | correlationId="demo-123"`.

**Expected:**
- One gateway access-log entry and the Insight service's entries for that request.
- On any entry, the **TraceID** link opens the trace in Jaeger, showing a gateway span with an
  Insight child span.

## 7. Telemetry outage does not break requests (FR-018, SC-008)

```bash
docker compose stop otel-collector loki jaeger
curl -i http://localhost:8080/api/challenges/openapi/v1.json
docker compose start otel-collector loki jaeger
```

**Expected:** `200`.

Don't restart the gateway while the collector is stopped: nginx can't resolve the collector's
syslog address then, so it exits and the app goes offline.

After the collector restarts, run `docker compose restart gateway`. nginx resolves the
collector's address only when it starts, so until then gateway access logs stop reaching Loki.
Service logs and traces recover on their own.

## 8. Restart, isolation and reset (US1-3, US1-4, US1-6, US1-7, FR-003, FR-006, FR-007)

```bash
docker compose down && docker compose up -d --wait
docker compose logs secrets-init
docker compose ps --format "{{.Name}} {{.Ports}}"
docker compose run --rm smoke db-isolation
docker compose down -v
```

**Expected:**
1. `secrets-init` logs `reusing existing local secret set`.
2. Every published port is bound to `127.0.0.1`. Only the gateway and Grafana are published.
3. Connecting to the `identity` database with Habit's credentials fails with
   `permission denied`.
4. After `down -v`, the next `up` logs `generated new local secret set`.

**Persistence check (FR-007).** Run this before the final `down -v` above.

```bash
docker compose exec postgres sh -c 'PGPASSWORD=$(cat /run/secrets/teampulse/habit_db_password) psql -h localhost -U habit_svc -d habit -c "create table if not exists persist_check(id int)"'
docker compose exec dynamodb-local curl -s http://localhost:8000 -H "X-Amz-Target: DynamoDB_20120810.CreateTable" -H "Content-Type: application/x-amz-json-1.0" -H "Authorization: AWS4-HMAC-SHA256 Credential=local/20260101/us-east-1/dynamodb/aws4_request, SignedHeaders=host, Signature=x" -d '{"TableName":"persist_check","AttributeDefinitions":[{"AttributeName":"id","AttributeType":"S"}],"KeySchema":[{"AttributeName":"id","KeyType":"HASH"}],"BillingMode":"PAY_PER_REQUEST"}'
docker compose down && docker compose up -d --wait
docker compose exec postgres sh -c 'PGPASSWORD=$(cat /run/secrets/teampulse/habit_db_password) psql -h localhost -U habit_svc -d habit -c "\dt persist_check"'
docker compose exec dynamodb-local curl -s http://localhost:8000 -H "X-Amz-Target: DynamoDB_20120810.ListTables" -H "Content-Type: application/x-amz-json-1.0" -H "Authorization: AWS4-HMAC-SHA256 Credential=local/20260101/us-east-1/dynamodb/aws4_request, SignedHeaders=host, Signature=x" -d '{}'
```

**Expected:** both the Postgres table and the DynamoDB table `persist_check` still exist after the
restart. If `curl` is missing from the DynamoDB Local image (research R9), T030 records the
alternative command.

## 9. Configuration fails fast (US2-6, FR-021)

```bash
docker compose run --rm --no-deps -e Auth__Issuer= insight
```

**Expected:** the container exits with a non-zero code. The log names `Auth__Issuer` and
contains no setting values.

## 10. Event bus stand-in (US5)

```bash
docker compose run --rm smoke dispatcher
docker compose logs event-dispatcher
```

**Expected:**
- The smoke check sends a batch with 2 well-formed entries and 1 malformed one.
- The result is `FailedEntryCount: 1`, with `EventId`s for the good entries and
  `MalformedDetail` for the bad one.
- The dispatcher logs `event_unrouted` twice (there are no rules yet) and `event_rejected`
  once, with no `data` content.

## 11. Developer test suites (FR-035, FR-036, SC-004, SC-009)

```bash
(cd backend && dotnet test)
npm ci
npm run build   # the app's type check and tests use the component library's build output
npm test
npm run lint
```

**Expected:** every suite passes. In particular:
- The BuildingBlocks token tests cover each rejection reason in data model section 1 (one
  `auth_failed` log each) and each role policy.
- Each service's contract test matches its YAML file.
- The token contrast test passes.
- The token-usage test finds no literal values in the app's styles that a token covers.

## 12. One token edit changes both UI parts (US4-1, SC-005)

1. Change `--tp-color-primary` in `frontend/ui-components/src/tokens/tokens.css`.
2. Run `docker compose up -d --build gateway`, then reload `http://localhost:8080`.
3. Run `npm run start -w @teampulse/ui-components` and open `http://localhost:3333`.

**Expected:** the app shell's accent colour and the progress ring in the preview both show the
new value. No other file was edited.

## 13. No secrets in the repository (SC-006)

```bash
docker run --rm -v "$PWD:/repo" ghcr.io/gitleaks/gitleaks:v8.30.1 git /repo
```

**Expected:** `no leaks found`. CI runs the same scan on every push.
