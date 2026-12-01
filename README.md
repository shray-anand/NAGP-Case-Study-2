# TeamPulse

TeamPulse is an internal wellness and team-engagement platform. Employees build habits and take
part in team challenges. Managers only ever see aggregated team trends, never an individual's
wellness data.

The system is six .NET services behind a gateway, a SvelteKit single-page app built on a Stencil
component library, and event-driven processing. The full design is in
[docs/architecture/system-design.md](docs/architecture/system-design.md).

### How the services work together

| Service | Owns | Talks to |
|---|---|---|
| **Identity** | Accounts, teams, roles, sessions (RS256 tokens) | Every other service validates its tokens with the public key; nothing calls it at request time |
| **Habit** | Private and team-shared habits | Publishes `HabitCreated`, `HabitCompleted` and `HabitArchived` to the event bus |
| **Event Tracking** | One entry per habit per day, done or missed, and each habit's streak | Asks Habit about the habit with the member's own token before storing an entry, then publishes `ActivityLogged`. Its `streak-processor` Lambda turns those events into streaks and publishes `StreakUpdated`. Streak reads come from its own streak store |
| **Challenge**, **Insight**, **Notification** | Team challenges, analytics, reminders | Consume the events in later releases |

Each service has its own database. A change and its event are written in one transaction (a
transactional outbox), and a background publisher sends the events to the bus: EventBridge in AWS,
the local `event-dispatcher` stand-in under Compose. If the bus is down, nothing is lost: the
events wait in the database and go out once it is back.

**The event pipeline.** One routing file, [`contracts/events/routing.json`](contracts/events/routing.json),
decides which consumer gets which event, in AWS and locally alike. Today it sends `ActivityLogged`
to `streak-processor`.
- **Consumers run asynchronously, never in a member's request.** Each delivery is independent, so
  one slow or failing consumer holds up nothing else.
- **Failed deliveries are retried twice with growing delays,** then parked in the consumer's
  dead-letter queue with the reason. An event that can never succeed, such as one failing its
  schema, is parked at once.
- **Repeats change nothing.** Every consumer records each event it has processed in the same step as
  the change it makes, so a repeated delivery is a no-op.
- **No outgoing event is lost.** The events a consumer publishes are saved with that record and
  sent again if a crash interrupted them.

The shared consumer module in [`backend/lambdas/shared`](backend/lambdas/shared) does all of this
once, for every consumer.

## Repository layout

| Folder | Contents |
|---|---|
| [`backend/`](backend/) | The .NET solution: the shared `building-blocks` libraries (`TeamPulse.BuildingBlocks`, and `TeamPulse.BuildingBlocks.Persistence` for the services with a Postgres database) and the six services, each with its tests and Dockerfile. `backend/lambdas/` holds the Node.js event consumers and their shared module |
| [`frontend/`](frontend/) | The SvelteKit app (`web`) and the Stencil component library with the design tokens (`ui-components`) |
| [`infra/`](infra/) | Infrastructure. `infra/local/` holds the local stand-ins for AWS and the smoke checks |
| [`contracts/`](contracts/) | The OpenAPI and event contracts, shared by the backend and the frontend |
| [`docs/`](docs/) | Requirements and architecture |
| [`specs/`](specs/) | Feature specifications, plans and tasks |

## Run it locally

The whole platform runs with Docker alone. You don't need an AWS account, the .NET SDK or Node.js.

### Prerequisites

- **Docker:** a current Docker Desktop, or Docker Engine with the Compose plugin (the
  `docker compose` command, not the old `docker-compose`).
  - Docker Engine inside WSL on Windows works too. Run every `docker compose` command from a WSL
    shell in the repository folder.
  - Check your setup with `docker version` and `docker compose version`.
- **Memory:** at least 4 GB available to Docker.
- **Ports:** `8080` (the app) and `3000` (Grafana) free on your machine.

### Start

```bash
docker compose up -d --wait
```

The first start builds the images and downloads the base images, which takes several minutes.
Later starts take well under three minutes. The command returns once every component reports
healthy.

On first start, the `secrets-init` container generates every password and the token-signing key
pair into a local Docker volume. No secret is stored in the repository or in an image.

### Check it

```bash
docker compose run --rm smoke
```

Every line should read `PASS`. The checks cover every component's health, gateway routing, the
API descriptions, correlation IDs, database isolation, the event bus stand-in, the identity
walkthrough (signing in, teams, registration, roles), and the habits walkthrough: two members
create a private and a shared habit, log a day done then missed, complete the habit, check what the
teammate sees, and follow every step's event onto the bus. The streaks walkthrough logs days and
waits for the streak to appear, corrects a day, parks an invalid event in the dead-letter queue, and
follows one request through the logs. Every walkthrough ends with a search of the logs for any
password, email address, session token or habit name.

Three load checks aren't part of the default run. Each reports its 95th percentile time:
- `docker compose run --rm smoke signin-load` signs in 50 times at once.
- `docker compose run --rm smoke habits-load` has 50 members log a day at once. 95% must finish
  within 2 seconds.
- `docker compose run --rm smoke streaks-load` has 10 members log a day at once (DynamoDB Local
  can't take the 50 that AWS can; to try more, set `STREAKS_LOAD_MEMBERS` in the shell that runs
  `docker compose`, for example `STREAKS_LOAD_MEMBERS=20 docker compose run --rm smoke streaks-load`). Every
  `StreakUpdated` must reach the bus within 10 seconds, and 95% of the new streaks must be readable
  within 5 seconds.

### Local addresses

| Address | What |
|---|---|
| <http://localhost:8080> | The app. Every API is under `/api/...` on the same address |
| <http://localhost:3000> | Grafana: logs (Loki) and traces (Jaeger), under **Explore** |

Both are bound to `127.0.0.1`, so they're reachable from your machine only.

Each service's API description is at `http://localhost:8080/api/<service>/openapi/v1.json`,
where `<service>` is `identity`, `habits`, `tracking`, `challenges` or `insights`. The same
contracts are in [`contracts/openapi/`](contracts/openapi/):

| Contract | Operations |
|---|---|
| [`identity.yaml`](contracts/openapi/identity.yaml) | Sign-in, registration, teams, `/me`, administration |
| [`habit.yaml`](contracts/openapi/habit.yaml) | Own habits (list, create, read, edit, complete or archive) and the team's shared habits |
| [`tracking.yaml`](contracts/openapi/tracking.yaml) | Log a day as done or missed, the activity history, and streak reads |

The events and their payloads are in [`contracts/events/`](contracts/events/): one JSON Schema per
event, plus the envelope every event shares, and `routing.json`, the rules that deliver them.

### Stop and reset

| Command | Effect |
|---|---|
| `docker compose stop` | Stops everything. Data and secrets are kept |
| `docker compose down` | Removes the containers. Data and secrets are kept |
| `docker compose down -v` | Removes the containers **and all data and secrets**. The next start generates a fresh set |

### Settings

The defaults need no configuration. To change them, copy `.env.example` to `.env` and edit it:

| Setting | Default | Purpose |
|---|---|---|
| `GATEWAY_PORT` | `8080` | Host port of the app |
| `GRAFANA_PORT` | `3000` | Host port of Grafana |
| `LOG_LEVEL` | `Information` | Log level of every service |
| `DELIVERY_RETRY_ATTEMPTS` | `2` | How often the local bus retries a failed delivery before dead-lettering it (0–5) |
| `DELIVERY_RETRY_BASE_DELAY_MS` | `2000` | The first retry's delay; each later one doubles it |
| `INVOKE_TIMEOUT_MS` | `10000` | How long a consumer may run before the attempt counts as failed |
| `MAX_CONCURRENT_INVOCATIONS` | `10` | How many consumer invocations the local bus runs at once; the rest wait for a slot |

### Troubleshooting

| Problem | Fix |
|---|---|
| `port is already allocated` or `address already in use` | Another program uses port 8080 or 3000. Set `GATEWAY_PORT` or `GRAFANA_PORT` in `.env`, for example `GATEWAY_PORT=8081`, and start again |
| `Cannot connect to the Docker daemon` | Docker isn't running. Start Docker Desktop, or the Docker service in WSL or Linux, and try again |
| The app stops responding after the telemetry stack was stopped | The gateway exits if it starts or restarts while `otel-collector` is stopped, because it can't resolve the collector's address. Run `docker compose start otel-collector`, then `docker compose up -d gateway` |
| Gateway entries stop appearing in Grafana after the collector was recreated | The gateway resolves the collector's address only when it starts. Run `docker compose restart gateway` |
| `docker compose up --wait` reports a container as unhealthy | Run `docker compose logs <name>` to see why. On a slow machine, run `docker compose up -d --wait` again: Grafana's first start can take a few minutes |

## Use it

### Signing in

Open <http://localhost:8080>. Without a session the app sends you to the sign-in page, and after
you sign in it takes you back to the page you asked for.

The platform starts with one administrator:

- **Email address:** `admin@teampulse.local`
- **Password:** generated on first start and different on every installation. Print it with:

  ```bash
  docker compose exec identity cat /run/secrets/teampulse/InitialAdmin__Password; echo
  ```

  Restarts keep it. `docker compose down -v` deletes it, and the next start generates a new one.

The email address is compared ignoring letter case and surrounding spaces.

**Sessions** last 60 minutes and aren't renewed: when one ends, the app sends you to sign in
again. **Sign out** in the header ends the session in this browser tab. Closing the tab ends it
too.

**Failed sign-ins** all get the same message, whatever the cause: an unknown email address, a
wrong password or a deactivated account. After 5 failures for one email address from one client
address within 15 minutes, that address pair is blocked for 15 minutes, even with the right
password. Other client addresses can still sign in to the account.

### Registering

Anyone can register as an employee of an existing team. A team must exist first: on a new
installation, sign in as the administrator and create one (see **Administration** below).

1. Open <http://localhost:8080/register>, or follow **Register** on the sign-in page.
2. Enter your email address, a display name and a password, and pick your team.
3. Submit. You're signed in straight away, as an employee of that team.

**Password rule:** 12 to 128 characters, nothing else. Spaces count, and a few unrelated words
make a strong password. An email address can have only one account; the check ignores letter case
and surrounding spaces.

Registration always creates an employee. Only an administrator can give someone another role.

### Administration

Administrators see **Administration** in the navigation. It has two pages:

| Page | What you can do |
|---|---|
| **Teams** (`/admin/teams`) | List the teams with their number of active members, and create a team. Team names are unique, ignoring letter case and surrounding spaces. Teams can't be renamed or deleted |
| **Users** (`/admin/users`) | List accounts, filtered by team, role and status. The filters are in the address, so a filtered view can be bookmarked. Change a role, choose the team a manager views, and deactivate or reactivate an account |

**Roles:**

| Role | Can |
|---|---|
| `employee` | Use the app for themselves |
| `manager` | As an employee, plus see aggregated trends for the one team they manage (from a later release). Making someone a manager requires choosing that team |
| `admin` | As an employee, plus everything under Administration |

Changing a user away from `manager` clears the team they managed.

**Deactivated** accounts can't sign in; they get the same message as a wrong password.
Reactivating restores access with the same password.

**When changes apply:** at the user's next sign-in. A session issued before the change keeps its
old role until it expires, at most 60 minutes later.

**The last administrator:** the platform always keeps at least one active administrator. Demoting
or deactivating the only one is refused. An administrator can step down once another active
administrator exists.

### Habits and activity logging

Every role has **Habits** in the navigation. A habit is one wellness activity you track daily:
exercise, hydration, sleep, mindfulness or nutrition. The type is fixed once the habit exists.

**The walkthrough: register → create an Activity → mark it missed / done / completed → view the history**

1. **Register** as in **Registering** above. You land on the dashboard, which says you have no
   habits yet.
2. **Create an Activity:** open **Habits → New habit**. Enter a name (up to 80 characters), an
   optional description, the activity type, and who can see it: **Only me** (the default) or
   **My team**, which shows the habit read-only to your teammates.
3. **Mark it done or missed:** the dashboard's **Today** list has **Done** and **Missed** for each
   active habit, and the progress ring shows how many you've done today. On the habit's page you can
   log today and the 7 days before, and change a day's status. If the service is briefly
   unreachable, the button says "Couldn't save. Try again." and nothing changes until you retry.
4. **Mark it completed:** on the habit's page, **Mark completed** finishes the habit for good. Its
   days stay in your history but can no longer be logged. **Archive** puts a habit away instead.
5. **View the history:** **Habits → Activity history** lists your entries, newest day first, with
   filters for the habit, activity type, status and date range (the last 30 days by default).

Search, filters and paging are kept in the address, so a filtered view survives a reload and can be
bookmarked. **Habits → Team habits** shows what your teammates share with the team.

**Privacy:** a private habit and every daily entry are visible to you only. A shared habit shows its
name, description, type and status to your teammates, never your entries. A manager's role, or an
administrator's, shows nothing more. Events and logs never carry a habit's name or description.

**Limits:** at most 50 active habits per member. Completed and archived habits don't count.

### Streaks

Each habit shows your **streak** on the dashboard, in the habit list and on the habit's page: the
current streak (consecutive done days) and your best so far.

- **What counts:** a run of consecutive calendar days all marked done. A missed day, or a day you
  didn't log, ends it.
- **Current:** the run that ends on your latest done day. It still counts the next day, before you
  log, so it doesn't reset every morning. It ends when you mark a later day as missed, or when two
  days pass without a done day.
- **Best:** the longest run in your entries as they stand now. Correcting a day within the 7-day
  window updates both numbers, and can lower your best.
- **Updates:** streaks are worked out in the background from the events, so after you log a day the
  card updates by itself within a few seconds, without a reload.

**Try it on a new installation:** create a habit and mark today as **Done**: the card shows a 1-day
streak. The app offers days only from the habit's creation date, so log yesterday with the API to
see the streak grow. Take your session token from the browser's session storage, and the habit ID
from the habit page's address:

```bash
curl -X PUT -H "Authorization: Bearer $TOKEN" -H "Content-Type: application/json" \
  -d '{"status":"done"}' "http://localhost:8080/api/tracking/habits/$HABIT_ID/entries/$(date -d yesterday +%F)"
```

Reload the dashboard: the card shows a 2-day streak. If the command answers `400`, your time zone is
far behind UTC: the service counts the habit's creation day in UTC, so "yesterday" falls outside the
logging window. Log today and yesterday on the next day instead.

**Privacy:** only you can read your streaks. Nobody else, whatever their role, can tell whether one
of your habits even exists: they get the same answer as for a habit with no streak. Teammates don't
see streaks on shared habits.

### Inspecting the event bus

The local bus stand-in keeps the last 500 events it accepted. Read them from inside the Compose
network (the dispatcher has no published port):

```bash
docker compose exec -T event-dispatcher node -e \
  "fetch('http://127.0.0.1:8080/_local/events?limit=10').then(r=>r.text()).then(console.log)"
```

Filter with `detailType=ActivityLogged` or `correlationId=<the X-Correlation-ID of a request>`.
`ActivityLogged` goes to `streak-processor`, and its `StreakUpdated` comes back under the same
correlation ID. The other events are logged as `event_unrouted` until their consumers arrive.

**The dead-letter queue.** Events a consumer couldn't process are parked in its dead-letter queue
with the reason. List them without removing anything:

```bash
docker compose exec -T event-dispatcher node -e \
  "fetch('http://127.0.0.1:8080/_local/dead-letters?function=streak-processor').then(r=>r.text()).then(console.log)"
```

Each message shows the event ID, type, correlation ID, the error code (`InvalidEvent` for an event
that can never succeed, `200` for a consumer that kept failing, `Timeout`) and the reason. In AWS the
same messages are in the `streak-processor-dlq` SQS queue.

**Follow one click:** copy the `X-Correlation-ID` of a request from the browser's developer tools.
In Grafana, **Explore**, Loki, query
`{service_name=~"tracking|event-dispatcher|streak-processor"} | correlationId="<id>"`. You see the
request, the delivery and the processing. Jaeger shows the same steps in one trace.

**Local limitations:** the local bus keeps pending retries in memory, so restarting
`event-dispatcher` drops them. ElasticMQ keeps the dead-letter queue in memory, so restarting it
empties the queue. In AWS both are durable.

## Develop

Developers also need the .NET SDK pinned in [`backend/global.json`](backend/global.json) and the
Node.js version in [`.nvmrc`](.nvmrc).

```bash
# .NET: run from backend/. The Identity, Habit and Tracking integration tests start Postgres (and,
# for Tracking, DynamoDB Local) containers with Testcontainers, so Docker must be reachable.
cd backend && dotnet test

# Node workspaces: run from the repository root. The streak processor's integration tests start
# DynamoDB Local with testcontainers, so Docker must be reachable here too.
npm ci
npm run build
npm run lint
npm test
```

The component library has a preview page: run `npm run start -w @teampulse/ui-components` and open
<http://localhost:3333>.
