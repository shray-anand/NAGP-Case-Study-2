# Quickstart: Habits and Activity Logging

These runnable checks prove that the slice works end to end. Each one names the requirement,
user story or success criterion it covers. The README's habits section and the walkthrough
("register → create Activity → mark it missed / done / completed") are the user-facing version of
steps 2–6.

The commands run from the repository root. On this machine Docker runs in WSL, so run
`docker compose …` from a WSL shell in `/mnt/c/Playground/NAGP/case-study-1` (CLAUDE.md). On
Windows PowerShell, type `curl.exe` instead of `curl`.

Shapes and status codes are defined in
[`contracts/openapi/habit.yaml`](../../contracts/openapi/habit.yaml) and
[`contracts/openapi/tracking.yaml`](../../contracts/openapi/tracking.yaml), the events in
[data model](data-model.md) section 5, and the rules in [data-model.md](data-model.md). This guide
doesn't repeat them.

## Prerequisites

- **Evaluators:** as slice 3. Docker only.
- **Developers:** as slice 3. The Habit and Tracking integration tests use the same Testcontainers
  Postgres as Identity, so `DOCKER_HOST` must reach Docker (slice 3 quickstart, prerequisites), or
  the tests run in an SDK container that mounts the WSL Docker socket.

To see what the event bus received, this guide uses the dispatcher's inspection endpoint
([contract](contracts/dispatcher-local-events.md)):

```bash
events() { docker compose exec -T event-dispatcher node -e \
  "fetch('http://127.0.0.1:8080/_local/events?'+process.argv[1]).then(r=>r.text()).then(console.log)" "$1"; }
```

## 1. Start or upgrade the stack (FR-038)

```bash
docker compose up -d --wait --build
docker compose logs habit tracking | grep -E 'Migrat|Applying'
```

**Expected:**
- Every container is healthy.
- The Habit and Tracking logs show their migrations being applied. That includes
  `outbox_messages` in both databases.
- **Install upgraded from slice 3:** nothing to reset. The two databases, their users and their
  passwords have existed since slice 2.

## 2. Create and manage habits (US1, SC-001)

1. Register a new employee, as in the slice 3 quickstart step 4, and land on the dashboard. It
   shows "No habits yet" with a link to create one.
2. Open **Habits → New habit**, and create "Drink 8 glasses of water" (hydration, private).
3. Create "Lunchtime walk" (exercise, **shared with team**).

**Expected:**
- **List:** both habits are listed, newest first, as active, with their type and visibility
  (US1-1).
- **Timing:** from registration to the first habit in under a minute (SC-001, together with step
  3).
- **Validation:** an empty name or an 81-character name shows a message under the field, never a
  server error (US1-2).
- **Search and filters:** typing `walk` in the search box narrows the list as you type. Choosing
  the type "Hydration" narrows it again. The address bar shows `?q=walk&type=hydration`, and
  reloading keeps both (US1-5, SC-008).
- **Edit:** renaming a habit or switching its visibility saves. The activity type is shown but
  can't be changed (US1-3, US1-4). Directly:
  ```bash
  curl -s -X PUT http://localhost:8080/api/habits/<id> -H "Authorization: Bearer $TOKEN" \
    -H 'Content-Type: application/json' \
    -d '{"name":"Lunchtime walk","visibility":"team-shared","activityType":"sleep"}'
  ```
  This returns `400` with `errors.activityType`.
- **Events:** `events 'detailType=HabitCreated&limit=2'` shows two `HabitCreated` events. Their
  `data` has `habitId`, `userId`, `teamId`, `activityType` and `visibility`, and **no name**
  (FR-021, FR-025).

## 3. Log days as done or missed (US2, SC-001)

1. On the dashboard, the "Today" list shows both habits as "Not logged", and the progress ring is
   at 0%.
2. Press **Done** on the water habit.
3. Open the walk habit and press **Missed** on yesterday, then **Done** on the same day.

**Expected:**
- **Step 2:** the badge shows "Done", and the ring shows 50% (US2-1, US2-8).
- **Step 3:** the day shows "Done". One entry exists for that day, not two (US2-2).
- **Events** for step 3:
  ```bash
  events 'detailType=ActivityLogged&limit=3'
  ```
  Newest first: `status: "done"` with `previousStatus: "missed"`, then `status: "missed"` with
  `previousStatus: null`, then the water habit's `done`. All three carry `activityId`, `habitId`,
  `activityType` and `activityDate` (FR-021, FR-024).
- **No-op:** pressing **Done** again on the same day changes nothing, and no new
  `ActivityLogged` appears (US2-3).
- **Window:** the strip offers only today and the previous 7 days. Through the API, a day 9 days
  ago, or tomorrow + 1, returns `400` with `errors.activityDate` (US2-4):
  ```bash
  curl -s -X PUT "http://localhost:8080/api/tracking/habits/<id>/entries/$(date -u -d '-9 day' +%F)" \
    -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' -d '{"status":"done"}'
  ```
- **Correlation:** sending `-H 'X-Correlation-ID: qs-log-1'` with a `PUT`, then running
  `events 'correlationId=qs-log-1'`, shows exactly that request's event. Searching Jaeger for the
  same correlation ID shows the request span and the `outbox publish` span (FR-027).

## 4. Complete and archive (US3)

1. On the water habit, press **Mark completed** and confirm.
2. Archive the walk habit.

**Expected:**
- **Completed:** the habit shows "Completed" with today's date. The day strip is read-only, and a
  direct `PUT` of a day returns `409` (US3-1, US2-5).
- **Events:** `events 'detailType=HabitCompleted&limit=1'` and
  `events 'detailType=HabitArchived&limit=1'` each show one event (FR-021).
- **Final:** `PUT …/status` with `{"status":"completed"}` on the completed habit returns `200`
  with no new event. `{"status":"active"}` returns `400` (US3-2).
- **Archived:** the walk habit leaves the default list. It's back under the status filter
  "Archived", and its history is kept (US1-6).

## 5. Activity history (US4, SC-008)

Open **Habits → History**.

**Expected:**
- **List:** the entries from step 3 are listed newest first, with habit names, including the
  archived and completed habits (US4-1, US4-4).
- **Filters:** type, status, habit and date range each narrow the list at once. The address bar
  reflects them, and a reload restores the same view (US4-2).
- **Date range:** a range ending before it starts, or spanning more than a year, is refused with a
  clear message (US4-3).

## 6. Team-shared habits and privacy (US5, FR-010 to FR-013, SC-006)

1. As user A, create a shared habit and a private one.
2. Register user B in the same team, and user C in another team.

**Expected:**
- **B, Habits → Team:** sees A's shared habit (name, description, type, status), not the private
  one, and no entries and no owner (US5-1, US5-2).
- **B via the API, on A's habits:**

  | Request | Shared habit | Private habit |
  |---|---|---|
  | `GET /api/habits/{id}` | `200`, `ownedByCaller: false` | `404` |
  | `PUT /api/habits/{id}` | `403` | `404` |
  | `PUT /api/tracking/habits/{id}/entries/<today>` | `403` | `404` |

- **C, and a manager or administrator who isn't in A's team** (make one in Administration →
  Users): `404` for both habits, and the team list never contains them. That includes a manager
  whose managed team is A's team (US5-3, FR-012).
- **Visibility changes:** after A switches the shared habit to private, or archives it, B's team
  list no longer shows it (US5-4, US5-5).
- **Entries:** `GET /api/tracking/entries?habitId=<A's habit>` as B returns an empty page (FR-020,
  US4-5).

## 7. The event bus is down (FR-023, SC-005)

```bash
docker compose stop event-dispatcher
# For two minutes, log a few days and complete a habit in the app.
docker compose logs --since 3m habit tracking | grep event_publish_failed | head -3
docker compose restart tracking           # unpublished events survive the restart
docker compose start event-dispatcher
```

**Expected:**
- **While the bus is down:** every action in the app succeeds. The logs show
  `event_publish_failed` warnings with `eventId` and `errorCode`, and no payloads.
- **After `start`:** within a minute, `events 'limit=20'` lists every event from the outage,
  including those recorded before the Tracking restart (SC-005).
- **Duplicates:** each `eventId` appears once. A duplicate is possible only if a process dies
  between the bus accepting a batch and the publisher marking it (research R4).

## 8. The Habit service is down (FR-017, US2-7)

```bash
docker compose stop habit
```

Press **Done** on any habit in the app.

**Expected:**
- The control shows "Couldn't save. Try again." The API returns `503`.
- `GET /api/tracking/entries` shows no new entry. The Tracking log has one
  `habit_lookup_failed` warning with `kind: unreachable` or `timeout`.
- After `docker compose start habit`, **Retry** succeeds.

## 9. Smoke checks (SC-003, SC-004, SC-007)

```bash
docker compose run --rm smoke habits
docker compose run --rm smoke habits-load
docker compose run --rm smoke            # all, including habits
```

**Expected:**
- **`habits`:** every step prints `PASS`. It covers:
  - two users in `Smoke Checks`, with a private and a shared habit
  - done, then missed, then completed
  - the teammate's view and their `403`
  - `HabitCreated`, `ActivityLogged` (with `previousStatus`) and `HabitCompleted` reaching the
    dispatcher within 10 s, each matched by its request's correlation ID (SC-004)
  - no marked habit name in any event, nor in Loki (SC-007)
- **`habits-load`:** reports the p95 of 50 day-logs at once. It passes under 2 s (SC-003).

## 10. Automated tests (FR-026, FR-033, FR-034, SC-004 to SC-007)

```bash
cd backend && dotnet build && dotnet test
cd .. && npm run build && npm run lint && npm test
```

**Expected:** every suite passes. Habit and Tracking each run:
- **Contract:** `ConformanceTests` against the new YAML, plus `ContractSchema` on every response
  body. **Event contract tests** check every recorded event against `envelope.schema.json` and
  its event schema. `ActivityTypeListTests` checks every copy of the list.
- **Privacy:** `HabitAccessMatrixTests` and `EntryPrivacyTests`, and the endpoint enumeration test
  (every endpoint needs a session, no user-identifier parameter) (SC-006).
- **Outbox:** the change and its event commit together. An event is published within 10 s, after
  a bus outage, after a restart, and never twice with two publishers (SC-004, SC-005).
- **Log and event privacy:** each class's captured logs and recorded events are searched for every
  habit name, description and token it used (SC-007).
- **Unit:** the habit transitions, the entry rules, the logging window and the outbox backoff.

The app's Vitest suite covers the date helpers, the filter and URL round trip, the history name
join, the dashboard count and the retry message. The library's suite covers `tp-status-badge` and
`tp-habit-card`, and the contrast test covers the new status tokens.

## 11. The walkthrough on a fresh installation (SC-002)

```bash
docker compose down -v && docker compose up -d --wait
```

Following only the README: register, create a habit, mark today missed, change it to done, mark
the habit completed, and open the history. **Expected:** under 5 minutes, with no step outside the
README (SC-002).
