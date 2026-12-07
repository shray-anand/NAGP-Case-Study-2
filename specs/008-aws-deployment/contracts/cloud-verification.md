# Contract: Cloud Verification

The `cloud` check belongs to the smoke harness (`infra/local/smoke`). It is named-only: `all`
doesn't run it. It runs on the deployer's host, started by `npm run verify -w @teampulse/aws`, which
supplies its environment. It uses only public endpoints and AWS APIs, never anything local-only.

## Environment

| Variable | Value | Set by `verify` from |
|---|---|---|
| `GATEWAY_URL` | `http://<LoadBalancerDnsName>` with the ALB as the edge, `https://<id>.cloudfront.net` behind CloudFront (system design D36) | `AppUrl` |
| `CLOUD_EDGE` | `alb` or `cloudfront` | `Edge` |
| `INITIAL_ADMIN_PASSWORD` | the administrator's password | Secrets Manager, `AdminPasswordSecretArn` |
| `CLOUD_ALB_URL` | `http://<LoadBalancerDnsName>` | `LoadBalancerDnsName` |
| `CLOUD_TASK_ADDRESSES` | comma-separated public IPv4 addresses of the running tasks; empty in the production variant | ECS and EC2 |
| `CLOUD_DATABASE_ENDPOINT` | the RDS host name | `DatabaseEndpoint` |
| `NOTIFICATION_LOG_GROUP` | `/teampulse/notifications` | fixed |
| `NOTIFICATION_QUEUE_URL` | the queue URL, for the reminder run | `NotificationQueueUrl` |
| `CLOUD_PIPELINE_MEMBERS` | members of team `Cloud <run>` who log in step 5; default 10, minimum 3 | passed through from the shell when set |
| `AWS_REGION` (and the shell's credentials) | the deployment's region | the shell |

`identity-client.ts` reads `INITIAL_ADMIN_PASSWORD` when set, and the secret file otherwise, so the
local checks are unchanged.

## Steps

Each step prints `PASS cloud: <label>` or `FAIL cloud: <label> - <reason>`, as every smoke check
does. The run creates its own teams (`Cloud <run>` and `Cloud solo <run>`) and members, so it can
be repeated on the same deployment.

| # | Step | Asserts | Spec |
|---|---|---|---|
| 1 | App over the edge | `GET /` and `GET /habits/team` both return 200 with the app's HTML; behind CloudFront, over HTTPS with a valid certificate (Node's default TLS verification); with the ALB as the edge, over HTTP (D36) | Story 1 #2; SC-004 |
| 2 | Administrator sign-in | sign-in returns a token; `GET /api/identity/me` with it (a `GET` through the edge with `Authorization`) returns the administrator | Story 1 #3; research R5 |
| 3 | Setup | create team `Cloud <run>` with `CLOUD_PIPELINE_MEMBERS` members and a manager of it, and team `Cloud solo <run>` with one member | – |
| 4 | Walkthrough | a member creates a habit, logs today `done`, changes it to `missed` and back to `done`, marks the habit `completed`, reads the history; every response matches its OpenAPI contract's shape. Every request of steps 1, 2 and 4 is timed: their p95 is under 2 s | Story 1 #4; SC-002; SC-004 |
| 5 | Pipeline | the members join a challenge on the habit's activity type, then each logs today done, all at once. For each member, the time from the log's response until their streak is ≥ 1, their own progress counts the day and holds `first-step`, and their own analytics show the day is measured: p95 under 10 s, and every member within 30 s. Within 10 s of the last log, the leaderboard shows the team with a score and the team's analytics bucket for today is shown; the solo team's bucket stays withheld | Story 2 #1–#2; SC-003 |
| 6 | Notifications | within 30 s, `/teampulse/notifications` holds exactly one `challenge-joined` and one `badge-awarded` entry per member, each valid against `notification-entry.schema.json`; no service log group contains them (a `FilterLogEvents` across `/teampulse/services/*` for one entry, its `notificationId` together with `schemaVersion` and `details`, finds nothing; the worker's `notification_delivered` log carries the ID alone by design) | Story 2 #3 |
| 7 | Reminder run | after the solo member creates a second habit and doesn't log it, a reminder message for today goes to the queue (as `reminders` sends it); within 60 s, exactly one `reminder` entry for that member, and none for members with nothing open | Story 2 #4 |
| 8 | Privacy | the manager's token gets 403 or 404 on every individual endpoint listed in the `insights` and `habits` smoke checks, except the two read under the caller's own ID: the entries list (200, empty) and the habit's streak (200, zeros, as for no data: `tracking.yaml`); and 200 on their team's aggregate | Story 3 #6 |
| 9 | Front door only | a TCP connect to each `CLOUD_TASK_ADDRESSES` entry on 8080 is refused or times out within 5 s; behind CloudFront, so is a `GET` to `CLOUD_ALB_URL/api/identity/me` (with the ALB as the edge, the ALB is the front door, D36) | Story 3 #1–#2; SC-005 |
| 10 | Database is private | `CLOUD_DATABASE_ENDPOINT` resolves only to addresses in `10.0.4.0/23` | Story 3 #3 |

The check never logs a token, a password or an entry's body; failures name the step, the
identifiers and the status codes only.

## The reminder message

`npm run reminders` and step 7 send this body (slice 8's research R10 transformer output) to the
schedule's queue, with `<id>` a new UUID and `<time>` the schedule's time on the given date
(`YYYY-MM-DDT17:00:00Z` for `reminder-due-daily`):

```json
{
  "version": "0", "id": "<id>", "detail-type": "ReminderDue", "source": "teampulse.scheduler",
  "account": "<account>", "time": "<time>", "region": "<region>", "resources": [],
  "detail": { "eventId": "<id>", "schemaVersion": 1, "occurredAt": "<time>",
              "correlationId": "<id>", "data": { "scheduledAt": "<time>" } }
}
```

A unit test renders the scheduled rule's input transformer from the synthesized template for the same
`id`, `time`, `account` and `region` and asserts the two bodies are equal.
