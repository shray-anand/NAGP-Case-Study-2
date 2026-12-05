# Quickstart: Insights and the Manager View

How to run this slice and check that it works, step by step. Each section names the spec items it
proves. Details live in the [contracts](contracts/README.md) and the [data model](data-model.md),
and aren't repeated here.

Commands for the stack run from a WSL shell in the repository, or prefixed with
`wsl -d Ubuntu-24.04 --cd "/mnt/c/Users/shrayanand/OneDrive - Nagarro/Documents/NAGP/ShrayAnand_3182153_TeamPulse" --` (CLAUDE.md, "Local stack").

## Prerequisites

- Slice 6's prerequisites: Docker in WSL, Node.js 26.13.1, the .NET 10 SDK, `npm ci`.
- For the .NET and Node integration tests: a reachable Docker daemon
  (`DOCKER_HOST=tcp://localhost:2375`). The Insight tests and the analytics aggregator's tests start
  DynamoDB Local.
- Two teams (create them in **Administration → Teams**): "North" with four members and "South" with
  one. Register them at http://localhost:8080/register, one browser profile or private window each.
  As the administrator, make a fifth account the **manager** of North (**Administration → Users**);
  it signs in again afterwards so its session carries the role (slice 3).

## 1. Start or upgrade the stack (FR-034)

```bash
docker compose up -d --build --wait
```

**Expect:** every service is healthy. The dispatcher's log shows `Loaded 8 routing rule(s)` and
`Created table insight-user-daily` and `insight-team-daily` (or `already exists`).

## 2. Your own analytics (US1, SC-001)

1. As North's first member, create "Morning run" (exercise) and "Lights out" (sleep). On the
   dashboard, mark "Morning run" **Done** and "Lights out" **Missed**.
2. Open **Analytics**. **Expect**, within a few seconds of logging: done 1, missed 1, completion
   rate 50%; today's points on the completion chart; an exercise streak of 1 today.
3. Change the type to **Exercise** and the range to **Last 7 days**. **Expect:** 100%, and the
   address bar holds `activityType=exercise&range=7`. Reload: the view is the same.
4. Change "Morning run" to **Missed** on the dashboard, then back to Analytics. **Expect:** done 0,
   missed 1 for exercise, and the streak back to 0 (US1 scenario 3).
5. Pick a custom range of 91 days, or one ending tomorrow. **Expect:** the date inputs don't allow
   it. Calling the API directly answers `400` with a message per field:

   ```bash
   curl -s -H "Authorization: Bearer $TOKEN" \
     "http://localhost:8080/api/insights/me?today=$(date +%F)&from=2026-01-01&to=$(date +%F)"
   ```

Past days for streak trends can't be logged on a new habit (slice 4's window). The `insights` smoke
check seeds them on the bus.

## 3. The team view and the minimum group size (US2, US4, SC-002, SC-007)

1. As North's second and third members, create an exercise habit each and mark it **Done**.
2. As North's manager, open **Team view**. **Expect**, within a few seconds of the third log:
   - today's exercise bucket shown: **3 contributors**, with the done and missed counts and the
     completion rate;
   - today's sleep bucket **withheld** (one contributor), drawn as a hatched gap marked "Not enough
     contributors", and the note that figures from fewer than 3 people are hidden;
   - the all-types figure for today equal to the exercise figure alone: the withheld sleep bucket
     doesn't count anywhere (FR-014).
3. As North's fourth member (an employee), open **Analytics**. **Expect:** "Your team" shows the
   same figures and the same gaps. They have no **Team view** link, and opening `/manager` sends
   them to `/analytics`.
4. As South's only member, open **Analytics**. **Expect:** "Your team" says there aren't enough
   contributors yet.
5. As the administrator, open **Team view**, choose North, then South. **Expect:** North as in step
   2; South entirely withheld.

## 4. Nobody reads anyone else (FR-007, FR-031, SC-006)

With the manager's token (`MANAGER`), North's and South's IDs (`NORTH`, `SOUTH`) and a member's
user ID (`MEMBER`):

```bash
T=$(date +%F)
curl -s -o /dev/null -w "%{http_code}\n" -H "Authorization: Bearer $MANAGER" "http://localhost:8080/api/insights/teams/$NORTH?today=$T&from=$T&to=$T"   # 200
curl -s -o /dev/null -w "%{http_code}\n" -H "Authorization: Bearer $MANAGER" "http://localhost:8080/api/insights/teams/$SOUTH?today=$T&from=$T&to=$T"   # 403
curl -s -o /dev/null -w "%{http_code}\n" -H "Authorization: Bearer $MANAGER" "http://localhost:8080/api/insights/users/$MEMBER?today=$T&from=$T&to=$T"   # 404
curl -s -H "Authorization: Bearer $MANAGER" "http://localhost:8080/api/insights/me?today=$T&from=$T&to=$T"   # the manager's own figures only
```

**Expect:** as commented. The North response contains no UUID except North's own ID.

## 5. What went through the pipeline (FR-017, FR-032, FR-033)

```bash
docker compose exec -T event-dispatcher node -e "fetch('http://127.0.0.1:8080/_local/dead-letters?function=analytics-aggregator').then(r=>r.text()).then(console.log)"
```

**Expect:** nothing dead-lettered. In Grafana → Explore → Loki,
`{service_name="analytics-aggregator"} | correlationId="<id>"` (the `X-Correlation-ID` of a log
request) shows its `event_processed` entry: IDs and the outcome, no activity type, status, date or
count.

## 6. Smoke checks (FR-034, SC-001, SC-002, SC-007, SC-008, SC-009)

```bash
docker compose run --rm smoke              # all, including insights
docker compose run --rm smoke insights     # just this slice
docker compose run --rm smoke insights-load   # named only: 10 members in one team
```

**Expect:** `insights` passes every step (research R15): own figures and streak trend, shown and
withheld buckets, the all-types figure built from shown buckets only, the access refusals, a
redelivery changing nothing, and the Loki scan. `insights-load` first logs one unmeasured day in
another team (a warm-up), then reports own analytics within 5 s at p95, each of five team buckets
shown within 5 s of its third log, all members counted within 10 s, and 90-day views under 1 s at
p95. Run it on a freshly reset stack (`docker compose down -v`), as slices 5 and 6 advise. On
DynamoDB Local the 10-member burst misses the first two targets; research R18 has the measurements
and the reason.

## 7. Automated tests (FR-011, FR-016, FR-030, FR-031, SC-003 to SC-007)

```bash
cd backend && DOCKER_HOST=tcp://localhost:2375 dotnet test   # includes Insight's policy, privacy and contract tests
cd .. && npm run build && DOCKER_HOST=tcp://localhost:2375 npm test
npm test -w @teampulse/analytics-aggregator                  # rule cases, property test, DynamoDB Local
```

**Expect:** all pass. Rerun one property-test seed with `ANALYTICS_PROPERTY_SEED=<seed>`.

## 8. The walkthrough on a fresh installation (SC-010)

On a fresh stack (`docker compose down -v && docker compose up -d --build --wait`), following the
README in under 10 minutes: log days as three members of one team, open your own analytics as one
of them, and open Team view as that team's manager, seeing the team's figures and nobody's own.
