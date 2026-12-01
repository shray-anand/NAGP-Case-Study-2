# Quickstart: Event Pipeline and Streaks

How to run this slice and check that it works, step by step. Each section names the spec items it
proves. Details live in the [contracts](contracts/README.md) and the [data model](data-model.md),
and aren't repeated here.

Commands for the stack run from a WSL shell in the repository, or prefixed with
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" --` (CLAUDE.md, "Local stack").

## Prerequisites

- Slice 4's prerequisites: Docker in WSL, Node.js 26.13.1, the .NET 10 SDK, `npm ci`.
- For the .NET and Node integration tests: a reachable Docker daemon
  (`DOCKER_HOST=tcp://localhost:2375`, see `specs/002-identity/quickstart.md`). The Tracking tests
  now start DynamoDB Local as well as Postgres, and the streak processor's tests start DynamoDB
  Local.

## 1. Start or upgrade the stack (FR-031)

```bash
docker compose up -d --build --wait
```

**Expect:** every service is healthy. The dispatcher becomes healthy only after it has created
`tracking-streaks` in DynamoDB Local (research R10). Its log shows
`Loaded 1 routing rule(s)` and `Created table tracking-streaks` (or `already exists` on later
starts).

## 2. A streak appears and grows (US1, SC-001)

1. Sign in at http://localhost:8080 as a member. Create a habit "Drink water".
2. On the dashboard, the card shows **No streak yet**.
3. Mark today as **Done**. Within a few seconds, without reloading, the card shows
   **1-day streak · Best: 1 day**.
4. Log yesterday as done through the API. The app offers only days from the habit's creation date,
   but slice 4's window accepts the day before it (spec Assumptions). Take the token from the
   browser's session storage and the habit ID from the URL:

   ```bash
   curl -s -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
     -d '{"status":"done"}' "http://localhost:8080/api/tracking/habits/$HABIT_ID/entries/$(date -d yesterday +%F)"
   ```

   Reload the dashboard after a few seconds: it shows **2-day streak · Best: 2 days**. So do
   `/habits` and the habit's page. The app re-reads by itself only after a log made in the app.

   If the command answers `400`, your time zone is far enough behind UTC that "yesterday" falls
   before the window: the service counts the habit's creation day in UTC. Log today and yesterday
   on the next day instead.
5. Change today to **Missed**. The card shows **No current streak · Best: 1 day**. The longest
   streak follows the entries as they now stand: only yesterday is still done.

The 3-day version of this test (two earlier days seeded on the bus, then today logged through the
API) is automated in the `streaks` smoke check (section 7).

## 3. Corrections and late logging (US2)

A fresh habit can't have days far enough back to show a late correction by hand. The `streaks`
smoke check covers US2 with seeded days (spec Assumptions). Its steps:

1. With days −3 and −1 done and day −2 unlogged, the streak is 1, ending yesterday. Day −2 then
   arrives as done: the streak becomes 3 (US2-1).
2. Day −2 changes to missed: the current streak becomes 1, and the longest streak drops to 1
   (US2-2).
3. Each change that moved a value has exactly one `StreakUpdated`, which you can list after the
   check has run. A repeat of the same status publishes nothing at all, not even `ActivityLogged`,
   as in slice 4:

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/events?detailType=StreakUpdated&limit=10').then(r=>r.text()).then(console.log)"
```

## 4. Privacy (US1-5, FR-021, SC-006)

With member A's token, read member B's habit streak, then with a manager's and an
administrator's token:

```bash
curl -s -H "Authorization: Bearer $TOKEN" "http://localhost:8080/api/tracking/habits/<B's habitId>/streak?today=$(date +%F)"
```

**Expect:** `200 {"habitId":"…","currentStreak":0,"longestStreak":0}` every time. That is
identical to a habit ID that doesn't exist, and `GET /api/tracking/streaks` lists only the
caller's own habits.

## 5. A failing event is dead-lettered (US3, SC-005)

Send an `ActivityLogged` with invalid `data` straight to the bus:

```bash
docker compose exec -T event-dispatcher node -e "
fetch('http://127.0.0.1:8080/', { method: 'POST',
  headers: { 'X-Amz-Target': 'AWSEvents.PutEvents', 'Content-Type': 'application/x-amz-json-1.1' },
  body: JSON.stringify({ Entries: [{ Source: 'teampulse.tracking', DetailType: 'ActivityLogged', EventBusName: 'teampulse',
    Detail: JSON.stringify({ eventId: crypto.randomUUID(), schemaVersion: 1, occurredAt: new Date().toISOString(),
      correlationId: 'quickstart-dlq', data: { status: 'done' } }) }] }) }).then(r => r.text()).then(console.log)"
```

Then list the dead-letter queue:

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/dead-letters?function=streak-processor').then(r=>r.text()).then(console.log)"
```

**Expect:**
- At once, one message with `correlationId` `quickstart-dlq`, `errorCode` `InvalidEvent`, and a
  reason naming the missing fields. It was dead-lettered without retries (FR-004).
- Logging another day in the app still updates the streak (US3-5).

To see retries, stop DynamoDB Local (`docker compose stop dynamodb-local`) and log a day. The
dispatcher logs `event_delivery_failed` and two `event_retry_scheduled` entries, then
`event_dead_lettered` with `errorCode` `200`. The day itself is stored normally, because logging
never waits for the consumer. Start DynamoDB Local again afterwards.

## 6. Follow one click (US4, FR-010)

1. Log a day in the browser and copy the `X-Correlation-ID` response header from the developer
   tools.
2. Grafana (http://localhost:3000), Explore, Loki: `{service_name=~"tracking|event-dispatcher|streak-processor"} | correlationId="<correlationId>"` (the correlation ID is structured metadata, so filter on it rather than searching the line).
   **Expect:**
   - `activity_logged` (tracking)
   - `event_routed` and `event_delivered` (dispatcher)
   - `event_processed` with outcome `applied` (streak-processor)
   - `event_routed` for `StreakUpdated`, matching no rule

   None of them contains the habit name.
3. Jaeger, through Grafana's Jaeger data source: open the trace. One trace holds the `PUT`
   request, the outbox publish, `deliver ActivityLogged`, `process ActivityLogged` and the
   `StreakUpdated` publish.

## 7. Smoke checks (SC-004, SC-005, SC-007)

```bash
docker compose run --rm smoke streaks        # also part of `all`
docker compose run --rm smoke streaks-load   # named only: 10 members at once
docker compose run --rm smoke                # everything in `all`
```

**Expect:** every step prints PASS.
- **`streaks`:**
  - The streak grows to 3: two days are seeded on the bus and today is logged through the API.
  - `StreakUpdated` arrives under the request's correlation ID.
  - The late fill and the correction give the expected values (section 3).
  - The invalid event is dead-lettered, and a later valid event is still processed.
  - Loki and the dead-letter listing hold no habit name or token.
- **`streaks-load`:** every `StreakUpdated` arrives within 10 s of its `ActivityLogged`, and the
  updated streak is readable within 5 s of the log in at least 95% of cases.

## 8. Automated tests (FR-015, FR-027, FR-028, SC-002, SC-003, SC-006)

```bash
cd backend && dotnet test        # Tracking: streak reads, privacy matrix, contract, StreakSnapshot cases
cd .. && npm run build && npm test   # lambdas (rules, consumer module, DynamoDB Local integration), dispatcher, app, library
```

Run just one part:

```bash
npm test -w @teampulse/streak-processor
npm test -w @teampulse/lambda-shared
dotnet test --project services/tracking/TeamPulse.Tracking.Tests --filter-class "*Streak*"   # from backend/
```

**Expect:** all green. The streak processor's property test reports 100 or more shuffled
orderings, all matching (SC-002). The redelivery test reports zero changed streaks and zero extra
`StreakUpdated` (SC-003).

## 9. The walkthrough on a fresh installation (SC-008)

```bash
docker compose down -v && docker compose up -d --build --wait
```

Follow the README:
1. Register and create a habit.
2. Mark today as done, and watch the streak appear.
3. Log yesterday with the API command, and watch it grow to 2.
4. List the dead-letter queue (section 5).

**Expect:** under 5 minutes in all.
