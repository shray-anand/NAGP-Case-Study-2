# Quickstart: Notifications and Reminders

How to run this slice and check that it works, step by step. Each section names the spec items it
proves. Details live in the [contracts](contracts/README.md) and the [data model](data-model.md),
and aren't repeated here.

Commands for the stack run from a WSL shell in the repository, or prefixed with
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" --` (CLAUDE.md, "Local stack").

## Prerequisites

- Slice 6's prerequisites: Docker in WSL, Node.js 26.13.1, the .NET 10 SDK, `npm ci`.
- For the .NET integration tests: a reachable Docker daemon (`DOCKER_HOST=tcp://localhost:2375`).
  The Notification tests start DynamoDB Local and ElasticMQ.
- A team, and three members of it (for section 5, two more in a second team). Register them at
  http://localhost:8080/register.

A helper used below, which runs a request inside the Compose network:

```bash
dispatcher() { docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080$1',{method:'${2:-GET}'}).then(r=>r.text()).then(console.log)"; }
```

## 1. Start or upgrade the stack (FR-025 to FR-028)

```bash
docker compose up -d --build --wait
```

**Expect:**
- Every service healthy, `notification` included.
- The dispatcher's log shows `Loaded 16 routing rule(s)` (slice 5's, slice 6's and slice 7's eight
  Lambda rules, then this slice's eight queue rules), `Armed reminder-due-daily for <the next
  17:00 UTC>`, and `Created table notification-reminders` (or `already exists`).
- `dispatcher /_local/dead-letters?queue=notification` answers `{"queue":"notification","count":0,…}`.

## 2. A first done day: the badge message (US2, SC-001, SC-007)

1. As a member, create "Morning run" (exercise) and "8 glasses" (hydration), and mark "Morning run"
   as done today on the dashboard.
2. Open Grafana (http://localhost:3000) → **Explore** → **Loki**, and run
   `{teampulse_log_stream="notifications"}`.

**Expect**, within a few seconds of the click: one entry with `kind` `badge-awarded`, `details`
`{"badgeId":"first-step"}`, the member's `userId`, and the `correlationId` of the logging request.
No entry contains "Morning run", the member's email or their token.

## 3. The reminder run (US1, FR-011 to FR-013)

1. Trigger today's run instead of waiting for 17:00 UTC:

   ```bash
   dispatcher "/_local/schedules/reminder-due-daily/run?date=$(date -u +%F)" POST
   ```

2. Query `{teampulse_log_stream="notifications"} | kind="reminder"`.

**Expect:** one `reminder` for the member, `about` today, `openHabits` listing only "8 glasses"'s
`habitId` with `hydration`. Members with no habits, or with every habit logged, get none.

3. Run the same command again. **Expect:** no new reminder (FR-009).
4. Mark "8 glasses" as missed, archive "Morning run", and trigger a run for tomorrow
   (`date -u -d tomorrow +%F`). **Expect:** a reminder for tomorrow listing "8 glasses" only:
   tomorrow has no entry yet, and an archived habit is never open.

## 4. A streak milestone (US2, FR-014)

Seed two earlier done days for "8 glasses" on the bus (as the `streaks` smoke check does with
`infra/local/smoke/src/bus-seed.ts`), then mark today done in the app.

**Expect:** one `streak-milestone` entry with `milestone` 3 for that habit, `activityType`
`hydration`. Seeding the same events again adds nothing.

## 5. Challenge messages and the group size (US3, FR-017 to FR-020)

1. As the administrator, create a challenge for today with a target of 1 day.
2. Join it with two members of the second team, then with three members of the first team.
   **Expect:** one `challenge-joined` entry per member, with the challenge's identifier, activity
   type, dates and target, and no name.
3. Every joined member marks a habit of that type as done today.

**Expect:** each of the three members of the first team gets `team-milestone` entries, ending with
one for `milestone` 100, `participants` 3. The two members of the second team get no
`team-milestone` entry at all. No member ever gets two entries with the same `notificationId`.

## 6. A message that can never succeed (US4, FR-007, SC-006)

Put a `HabitCreated` with invalid `data` on the bus:

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/',{method:'POST',headers:{'X-Amz-Target':'AWSEvents.PutEvents','Content-Type':'application/x-amz-json-1.1'},body:JSON.stringify({Entries:[{Source:'teampulse.habit',DetailType:'HabitCreated',EventBusName:'teampulse',Detail:JSON.stringify({eventId:crypto.randomUUID(),schemaVersion:1,occurredAt:new Date().toISOString(),correlationId:'quickstart-invalid',data:{}})}]})}).then(r=>r.text()).then(console.log)"
dispatcher "/_local/dead-letters?queue=notification"
```

**Expect,** within a minute: the message in the listing with `errorCode` `InvalidEvent` and an
`errorMessage` naming the missing property. Steps 2 to 5 still work afterwards.

## 7. Automated checks

```bash
cd backend && dotnet build && dotnet test --project services/notification/TeamPulse.Notification.Tests
dotnet test --project building-blocks/TeamPulse.BuildingBlocks.Tests      # WriteAsync, classification
cd .. && npm run build && npm run lint && npm test -w @teampulse/event-dispatcher
docker compose run --rm smoke dispatcher
docker compose run --rm smoke notifications
docker compose down -v && docker compose up -d --build --wait && docker compose run --rm smoke notifications-load
```

**Expect:** everything passes. The property test (SC-003) runs at least 100 scenarios; rerun one
with `NOTIFICATION_PROPERTY_SEED=<seed>`. `notifications-load` prints the p95 of join, badge and
streak entries (each under 10 s, SC-001) and the reminder run's duration for 100 habits (under 60 s, SC-002).
Run it with no other TeamPulse stack on the machine: with two stacks at once every timing goes over
its limit (research R19).

## 8. Privacy (SC-005)

```bash
docker compose run --rm smoke notifications
```

Its last steps search Loki, the notification entries and the dead-letter listing for the habit
names, challenge names, emails and tokens it used, and expect zero matches. By hand: in Grafana,
`{teampulse_log_stream="notifications"} |= "Morning run"` returns nothing.
