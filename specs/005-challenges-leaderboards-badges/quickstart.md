# Quickstart: Challenges, Leaderboards and Badges

How to run this slice and check that it works, step by step. Each section names the spec items it
proves. Details live in the [contracts](contracts/README.md) and the [data model](data-model.md),
and aren't repeated here.

Commands for the stack run from a WSL shell in the repository, or prefixed with
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" --` (CLAUDE.md, "Local stack").

## Prerequisites

- Slice 5's prerequisites: Docker in WSL, Node.js 26.13.1, the .NET 10 SDK, `npm ci`.
- For the .NET and Node integration tests: a reachable Docker daemon
  (`DOCKER_HOST=tcp://localhost:2375`). The Challenge tests start Postgres and DynamoDB Local, and
  the challenge processor's tests start DynamoDB Local.
- At least two teams (create them in **Administration → Teams**) and four members: three in one
  team and one in the other. Register them at http://localhost:8080/register, one browser profile
  or private window each.

## 1. Start or upgrade the stack (FR-034)

```bash
docker compose up -d --build --wait
```

**Expect:** every service is healthy. The dispatcher's log shows `Loaded 5 routing rule(s)` and
`Created table challenge-progress` (or `already exists`). The Challenge service's log shows its
migrations applied.

## 2. An administrator creates challenges (US1)

1. Sign in as `admin@teampulse.local` (password: `docker compose exec identity cat
   /run/secrets/teampulse/InitialAdmin__Password`). Open **Administration → Challenges**.
2. Create "January Move": exercise, start today, end in 29 days, target 2. It appears in the list.
3. Try an end date before the start, a start yesterday, 91 days, and a target of 31 for a 30-day
   challenge. **Expect:** nothing is created, and each problem appears under its field.
4. Create "Duplicate by mistake" and delete it. **Expect:** it disappears from every list.
5. Sign in as a member and call `POST /api/challenges` with your token. **Expect:** `403`.

## 3. Members find and join (US2)

1. As a member, open **Challenges**. Change the status, activity type and dates. **Expect:** the
   list follows each change at once, and the address bar holds the filters. Reloading keeps them.
2. Open "January Move". It shows the last day to join (the end date minus 1, because the target
   is 2). Press **Join**. **Expect:** "You're taking part".
3. If the member has no exercise habit, the page says so and links to creating one. Create
   "Morning run" (exercise).
4. Call the join again with the API. **Expect:** `200`, nothing changes.

   ```bash
   curl -s -o /dev/null -w "%{http_code}\n" -X PUT -H "Authorization: Bearer $TOKEN" \
     "http://localhost:8080/api/challenges/$CHALLENGE_ID/enrollment?today=$(date +%F)"
   ```

5. Join with all four members.
6. As the administrator, try to delete "January Move". **Expect:** "People have joined this
   challenge, so it can't be deleted."

## 4. Progress and the leaderboard (US3, SC-001, SC-006)

1. As a member of the three-person team, mark "Morning run" as **Done** on the dashboard.
   **Expect**, within a few seconds and without a reload:
   - the dashboard's challenge card shows **1 of 2 days** (50%);
   - on the challenge page, the leaderboard ranks the three-person team at **16%** (1 of the
     team's 6 target days, rounded down), with **1 day** and **3 participants**, marked "Your team";
   - the one-person team is listed as **Not enough participants yet**, with no figures.
2. Sign in as the one-person team's member. **Expect:** their own team still shows no figures to
   them (FR-016).
3. Sign in as a manager. **Expect:** the same leaderboard, and no way to see any person's progress.
4. Change the run back to **Missed**. **Expect:** progress returns to 0 of 2, and the team to 0%.

The automated version (with day-level checks of the events) is the `challenges` smoke check
(section 7).

## 5. Badges (US4, SC-002)

1. As the member from section 4, open **Challenges → Badges**. **Expect:** **First step** earned
   today (from the done day in section 4, even though it was later changed to missed: badges are
   never withdrawn). The other four are shown as not earned, each with what it asks for.
2. As the administrator, create an exercise challenge starting today with target 1. Join it as the
   member, then mark "Morning run" as done again. **Expect:** **Challenge finisher** appears within
   a few seconds, and "January Move" shows 1 of 2 days again.
3. Mark a habit as **Completed**. **Expect:** **Goal achieved** within a few seconds.
4. The 7-day streak badge needs earlier days, which the app can't log on a new habit. The
   `challenges` smoke check seeds them on the bus.

## 6. What went over the bus (FR-030, FR-032, FR-033)

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/events?detailType=ChallengeProgressUpdated&limit=5').then(r=>r.text()).then(console.log)"
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/events?detailType=BadgeAwarded&limit=5').then(r=>r.text()).then(console.log)"
```

**Expect:** identifiers, dates and counts only. No challenge name, habit name or badge name. Each
event's `correlationId` is the one returned by the request that caused it (the `X-Correlation-ID`
response header). In Grafana → Explore → Loki:
`{service_name="challenge-processor"} | correlationId="<id>"` shows the processor's entries for
that click.

Nothing should be dead-lettered:

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/dead-letters?function=challenge-processor').then(r=>r.text()).then(console.log)"
```

## 7. Smoke checks (FR-034, SC-001, SC-006, SC-007)

```bash
docker compose run --rm smoke              # all, including challenges
docker compose run --rm smoke challenges   # just this slice
docker compose run --rm smoke challenges-load   # named only: 10 members, 2 teams
```

**Expect:** `challenges` passes every step (research R16): progress, standings and suppression,
the four events, the three badges, the delete rules, and the Loki scan. `challenges-load` reports
own progress visible within 5 s at p95 and every `ChallengeProgressUpdated` within 10 s. Run it on
a freshly reset stack (`docker compose down -v`), as slice 5's load check advises.

## 8. Automated tests (FR-022, FR-030, FR-031, SC-003, SC-004, SC-005)

```bash
cd backend && DOCKER_HOST=tcp://localhost:2375 dotnet test   # includes Challenge's unit, integration, privacy and contract tests
cd .. && npm run build && DOCKER_HOST=tcp://localhost:2375 npm test
npm test -w @teampulse/challenge-processor                    # scoring and badge cases, property test, DynamoDB Local
```

**Expect:** all pass. Rerun one property-test seed with `CHALLENGE_PROPERTY_SEED=<seed>`.

## 9. The walkthrough on a fresh installation (SC-009)

On a fresh stack (`docker compose down -v && docker compose up -d --build --wait`), following the
README in under 10 minutes: create a challenge as the administrator, join it as a member, mark a
habit of its type as done, and see your own progress, your team on the leaderboard (without
figures until 3 teammates join) and the **First step** badge.
