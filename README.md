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
| **Challenge** | Team challenges, who joined, each member's progress, team standings and badges | Publishes `ChallengeJoined` when a member joins. Its `challenge-processor` Lambda turns joins, logged days, streaks and completed habits into progress, team standings and badges, and publishes `ChallengeProgressUpdated` and `BadgeAwarded`. Progress, leaderboard and badge reads come from its own progress store |
| **Insight** | Each member's own analytics and each team's aggregates | Its `analytics-aggregator` Lambda turns logged days, streaks and completed habits into daily figures per member and per team. Reads come from its own analytics store, and a team's figures are only ever aggregates of at least 3 people |
| **Notification** | Reminders, challenge updates and milestone messages, delivered as log entries for operators | No API. Reads its own queue, which the bus fills with the habit, tracking and challenge events and a daily `ReminderDue`. Keeps what it needs (habits, logged days, participants, what it has sent) in its own table |

Each service has its own database. A change and its event are written in one transaction (a
transactional outbox), and a background publisher sends the events to the bus: EventBridge in AWS,
the local `event-dispatcher` stand-in under Compose. If the bus is down, nothing is lost: the
events wait in the database and go out once it is back.

**The event pipeline.** One routing file, [`contracts/events/routing.json`](contracts/events/routing.json),
decides which consumer gets which event, in AWS and locally alike. Today it sends `ActivityLogged`
to `streak-processor`, `challenge-processor` and `analytics-aggregator`, `ChallengeJoined` to
`challenge-processor`, and `StreakUpdated` and `HabitCompleted` to `challenge-processor` and
`analytics-aggregator`. Every event the Notification worker handles also goes to its SQS queue,
`notification`, and [`contracts/events/schedules.json`](contracts/events/schedules.json) puts a
`ReminderDue` on that queue once a day.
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

## Demo recording

The demo recording is in two parts, in [this Google Drive folder](https://drive.google.com/drive/folders/1QeiOpMDrS7UDgWXSfog9AczA3R8vySV7?usp=sharing). Both were recorded
against the AWS deployment:
- **Part 1 (about 10 minutes):** the app as an employee uses it.
- **Part 2 (about 9 minutes):** the administrator's pages, then the AWS deployment in the console.

[Walkthrough screenshots](docs/walkthrough/screenshots/README.md) show every page at 1440 px and
360 px wide: signing in, the dashboard, habits and the week ribbon, the history, challenges and the
leaderboard, badges, analytics, the manager's team view and the administration pages.

| Dashboard | Analytics | Team view (manager) |
|---|---|---|
| ![Dashboard](docs/walkthrough/screenshots/04-dashboard-1440.png) | ![Analytics](docs/walkthrough/screenshots/14-analytics-1440.png) | ![Team view](docs/walkthrough/screenshots/15-manager-1440.png) |

## Repository layout

| Folder | Contents |
|---|---|
| [`backend/`](backend/) | The .NET solution: the shared `building-blocks` libraries (`TeamPulse.BuildingBlocks`, and `TeamPulse.BuildingBlocks.Persistence` for the services with a Postgres database) and the six services, each with its tests and Dockerfile. `backend/lambdas/` holds the Node.js event consumers and their shared module |
| [`frontend/`](frontend/) | The SvelteKit app (`web`) and the Stencil component library with the design tokens (`ui-components`) |
| [`infra/`](infra/) | Infrastructure. `infra/local/` holds the local stand-ins for AWS and the smoke checks. `infra/aws/` holds the AWS CDK app and the deployment scripts |
| [`contracts/`](contracts/) | The OpenAPI and event contracts, shared by the backend and the frontend |
| [`docs/`](docs/) | Requirements, architecture and the AWS deployment guide |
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
follows one request through the logs. The challenges walkthrough has an administrator create
challenges, four members in two teams join one, and one member log a day: it waits for their
progress, the team's standing and the badges, checks that the one-member team shows no figures,
follows every event onto the bus, and checks that nothing is left in the dead-letter queue. The
insights walkthrough has a fresh team of four log days: it waits for a member's own analytics and
streak trend, makes a fifth account the team's manager, checks that a day logged by 3 people is
shown to the manager and one logged by 1 person is hidden, that nobody reads another team or a
person, that delivering an event twice changes nothing, and that a one-person team sees no figures.
The notifications walkthrough runs the reminder for a day with open, logged and closed habits,
earns a badge and a 3-day streak, has five members in two teams join a challenge (only the team
of three hears about its progress), parks an invalid event in the notification dead-letter queue,
and reads every message back from Loki. Every walkthrough ends with a search of the logs for any
password, email address, session token, habit name or challenge name.

Five load checks aren't part of the default run. Each reports its 95th percentile time:
- `docker compose run --rm smoke signin-load` signs in 50 times at once.
- `docker compose run --rm smoke habits-load` has 50 members log a day at once. 95% must finish
  within 2 seconds.
- `docker compose run --rm smoke streaks-load` has 10 members log a day at once (DynamoDB Local
  can't take the 50 that AWS can; to try more, set `STREAKS_LOAD_MEMBERS` in the shell that runs
  `docker compose`, for example `STREAKS_LOAD_MEMBERS=20 docker compose run --rm smoke streaks-load`). Every
  `StreakUpdated` must reach the bus within 10 seconds, and 95% of the new streaks must be readable
  within 5 seconds.
- `docker compose run --rm smoke challenges-load` has 10 members in two teams join a challenge and
  log a day at once (`CHALLENGES_LOAD_MEMBERS` changes the number). 95% of the members must see
  their own progress, and their **First step** badge, within 5 seconds; every
  `ChallengeProgressUpdated` must reach the bus within 10 seconds of its `ActivityLogged`; and with
  100 challenges, 95% of list filter changes must answer within 1 second. Run it on a freshly reset
  stack (`docker compose down -v`).
- `docker compose run --rm smoke insights-load` has 10 members of a fresh team log a day at once
  (`INSIGHTS_LOAD_MEMBERS` changes the number). 95% must see the day in their own analytics within
  5 seconds; each team figure must appear within 5 seconds of its third contributor's log; and with
  90 days of history, 95% of 90-day reads must answer within 1 second. Run it on a freshly reset
  stack too.
- `docker compose run --rm smoke notifications-load` has 10 members join a challenge, earn a badge
  and reach a 3-day streak at once (`NOTIFICATIONS_LOAD_ACTIVE`): 95% of each kind of message must be
  readable in Loki within 10 seconds. Then 50 more members with two habits each
  (`NOTIFICATIONS_LOAD_MEMBERS`) get one reminder run, which must deliver every expected reminder
  within 60 seconds. Run it on a freshly reset stack.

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
| `SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION` | empty (17:00 UTC) | The daily reminder run's time, as `cron(<minute> <hour> * * ? *)` in UTC |
| `SCHEDULES_ENABLED` | `true` | `false` turns off the daily reminder timer; a run can still be triggered by hand |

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

Administrators see **Administration** in the navigation. It has three pages:

| Page | What you can do |
|---|---|
| **Teams** (`/admin/teams`) | List the teams with their number of active members, and create a team. Team names are unique, ignoring letter case and surrounding spaces. Teams can't be renamed or deleted |
| **Users** (`/admin/users`) | List accounts, filtered by team, role and status. The filters are in the address, so a filtered view can be bookmarked. Change a role, choose the team a manager views, and deactivate or reactivate an account |
| **Challenges** (`/admin/challenges`) | Create a challenge, list every challenge, and delete one nobody has joined (see **Challenges, leaderboards and badges** below) |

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

### Challenges, leaderboards and badges

Every role has **Challenges** in the navigation. A challenge is a time-boxed team competition on one
activity type: for example "exercise on at least 15 of the next 30 days".

**The walkthrough: create a challenge → join it → mark a day done → see your progress, your team and
a badge**

1. **Create (administrators):** **Administration → Challenges**. Enter a name, an optional
   description, the activity type, a start date (today or later), an end date (at most 90 days,
   counting both ends) and a target: the number of done days each participant aims for, from 1 to
   the challenge's number of days. Press **Create challenge**. Nothing about a challenge can change
   afterwards. A challenge nobody has joined can be deleted; once anybody has joined, the row says
   "People have joined this challenge, so it can't be deleted."
2. **Find and join (everyone):** **Challenges** lists active and upcoming challenges by default. Tick
   **Ended** to see past ones, or filter by activity type and dates; the filters stay in the
   address. Open one and press **Join challenge**: the page says "You're taking part", and you take
   part as a member of your own team. Members can't leave.
3. **Mark a day done:** log a habit of the challenge's activity type as **Done**, from the dashboard
   or the habit's page. If you have no such habit, the challenge page links to creating one.
4. **See the results,** within a few seconds and without a reload:
   - the dashboard's **Challenges** section and the challenge page show **Your progress**, for
     example "1 of 2 days";
   - the **Team standings** table ranks every team, marks yours "Your team", and shows each team's
     percent complete, total days and participants;
   - **Challenges → Badges** shows **First step**, earned today.

**The rules:**
- **Last day to join:** the end date minus the target plus one, so everyone who joins can still reach
  the target. The challenge page shows it. After it, joining is refused with "The target can no
  longer be reached in the days left."
- **What counts:** each day from the day you joined (or the start date, if later) to the end date on
  which at least one of your habits of the challenge's activity type is done. Two such habits done on
  the same day count once. Correcting the day to missed takes it off again. A done day on your join
  day counts even if you logged it before joining.
- **Team standing:** the average of each participant's progress toward the target, each capped at
  100%, rounded down. Teams are ranked by it; equal values share a rank (1, 1, 3). "Days" is the
  team's total counted days.
- **Minimum group size:** a team with fewer than 3 participants is listed as "Not enough participants
  yet", with no figures, for everyone, its own members included. Otherwise a member could work out a
  teammate's progress from their own.
- **Provisional and final results:** after the end date the table says "Provisional until {date}:
  late days can still be logged". Days can be logged up to 7 days late, so the results become final
  10 days after the end.
- **Badges:** **First step** (your first done day), **One week strong** and **Thirty-day habit** (a
  7- or 30-day streak on one habit), **Goal achieved** (a habit marked completed) and **Challenge
  finisher** (reaching a challenge's target). Each is awarded once, the moment its rule is first met,
  and is never taken away, even if a later correction undoes what earned it.

**Privacy:** your progress and your badges are readable by you only. Managers and administrators see
exactly what members see: the challenges, and team-level standings. Nobody can list who joined a
challenge. Events and logs carry identifiers, dates and counts only: never a challenge's name or
description, a habit's name or a badge's name.

**Try the badges on a new installation:** the seven-day streak badge needs earlier days, which the
app can't log on a new habit. The `challenges` smoke check seeds them on the bus.

### Analytics and the team view

Every role has **Analytics** in the navigation. Managers and administrators also have **Team view**.

**The walkthrough: mark days done or missed → view your analytics → view your team's**

1. Log a few days on your habits, as **Done** or **Missed** (see **Habits and activity logging**).
2. **Analytics** shows **You**, within a few seconds of each log: a summary (done, missed, completion
   rate and habits completed), a chart of your completion rate per day, your done days per activity
   type, and your streak on each day per type, with **Longest run in this period** and **Best
   streak**. Choose an activity type, or **Last 7 days**, **Last 30 days** (the default), **Last 90
   days** or **Custom** (any range of up to 90 days within the last year). The choices stay in the
   address, so a reload or a shared link shows the same view.
3. Below, **Your team** shows your team's completion rate per day and its summary for the same
   range and type.
4. **Team view** (managers and administrators) shows a team's summary (contributors, done, missed,
   completion rate), its completion rate overall and per activity type, and its done days per type.
   Managers see the team they manage; administrators choose any team.

**The rules:**
- **Completion rate:** done days divided by done and missed days, rounded to a whole percent. A day
  with nothing logged has no rate, and the chart leaves a gap.
- **Who reads which team:** everyone reads their own team; a manager also reads the team they
  manage; an administrator reads any team. Any other team is refused with "You can't view this
  team's analytics.", the same for a team that doesn't exist.
- **Minimum group size of 3:** a team's figure for one day and one activity type is shown only when
  at least 3 different people logged that day and type. Otherwise it is hidden, drawn as a hatched
  gap and listed as "Not enough contributors". The page then says: "Figures from fewer than 3 people
  are hidden to protect individuals. Totals include only the figures shown."
- **Why totals can look smaller than expected:** a total adds up only the figures that are shown, so
  a hidden day or type is left out of it rather than counted. Otherwise subtracting the shown figures
  from the total would reveal the hidden one.

**Privacy:** nobody but you reads your own analytics, whatever their role. Managers and
administrators see only team aggregates of at least 3 people: no response names a member or carries
a member's figures. Events and logs carry identifiers, dates and counts only, never a habit's name.

### Notifications and reminders

TeamPulse sends five kinds of notification. Each goes to one member, about something of their own,
and each is sent once, however often the event behind it is delivered:

| Kind | When |
|---|---|
| `reminder` | Once a day, at 17:00 UTC: to each member with at least one active habit that has no entry for the day, listing those habits. Habits created later, archived or completed don't count |
| `streak-milestone` | A habit's streak first reaches 3, 7, 14, 30, 60 or 100 days |
| `badge-awarded` | A badge is earned |
| `challenge-joined` | A member joins a challenge: the challenge's activity type, dates and target |
| `team-milestone` | A team's standing first reaches 25, 50, 75 or 100% complete: to each participant of that team |

**Minimum group size:** a team with fewer than 3 participants gets no `team-milestone` at all, so no
member can work out a teammate's progress from one. A team that later reaches 3 hears only about the
highest milestone it has reached by then. A member who joins after a milestone was announced misses
that one.

**Delivery:** a notification is a structured log entry, not an email or an in-app message. It carries
the member's identifier, the kind, identifiers, dates and counts: never a habit's or challenge's
name, an email address or anything a member typed. Entries are kept apart from the services'
operational logs, for operators only: under their own label in Loki locally, in their own log group
(`/teampulse/notifications`) in AWS. No API, page or role in the app can read them.

**Read them** in Grafana (<http://localhost:3000>), **Explore**, Loki. The queries are in
[notification-delivery.md](specs/007-notifications-reminders/contracts/notification-delivery.md):

```logql
{teampulse_log_stream="notifications"}                                     # every entry
{teampulse_log_stream="notifications"} | userId="<member's id>"            # one member's
{teampulse_log_stream="notifications"} | kind="reminder" | json | about="2026-12-04"
{teampulse_log_stream="notifications"} | correlationId="<request's id>"     # caused by one request
```

**The walkthrough: create a habit → mark it done → see the badge message → leave one open → see the
reminder**

1. Sign in as a member, create "Morning run" (exercise) and "8 glasses" (hydration), and mark
   "Morning run" as **Done** today.
2. In Grafana, run `{teampulse_log_stream="notifications"}`. Within a few seconds there is one
   `badge-awarded` entry, `details` `{"badgeId":"first-step"}`, with the correlation ID of your
   request.
3. Trigger today's reminder run instead of waiting for 17:00 UTC (the date is the day to remind
   about, in UTC):

   ```bash
   docker compose exec -T event-dispatcher node -e \
     "fetch('http://127.0.0.1:8080/_local/schedules/reminder-due-daily/run?date=$(date -u +%F)',{method:'POST'}).then(r=>r.text()).then(console.log)"
   ```

4. Run `{teampulse_log_stream="notifications"} | kind="reminder"`: one reminder, listing "8 glasses"
   only. Running it again for the same day sends nothing more.

`SCHEDULE_REMINDER_DUE_DAILY_EXPRESSION` changes the daily time; `SCHEDULES_ENABLED=false` turns
the daily timer off, and the run above still works.

**Messages that can never succeed,** such as an event failing its schema, are set aside at once in
the notification queue's dead-letter queue, and the rest go on. List them:

```bash
docker compose exec -T event-dispatcher node -e \
  "fetch('http://127.0.0.1:8080/_local/dead-letters?queue=notification').then(r=>r.text()).then(console.log)"
```

Messages that fail for a passing reason, such as the store being unavailable, are retried with
growing delays and reach the dead-letter queue after 5 attempts. In AWS it is the
`notification-dlq` SQS queue.

### Inspecting the event bus

The local bus stand-in keeps the last 500 events it accepted. Read them from inside the Compose
network (the dispatcher has no published port):

```bash
docker compose exec -T event-dispatcher node -e \
  "fetch('http://127.0.0.1:8080/_local/events?limit=10').then(r=>r.text()).then(console.log)"
```

Filter with `detailType=ActivityLogged` or `correlationId=<the X-Correlation-ID of a request>`.
`ActivityLogged` goes to `streak-processor`, `challenge-processor` and `analytics-aggregator`. Their `StreakUpdated`,
`ChallengeProgressUpdated` and `BadgeAwarded` come back under the same correlation ID, and a join's
`ChallengeJoined` under the join's. Every event also goes to the `notification` queue, and the
entry shows the rules that matched it.

**The dead-letter queue.** Events a consumer couldn't process are parked in its dead-letter queue
with the reason. List them without removing anything:

```bash
docker compose exec -T event-dispatcher node -e \
  "fetch('http://127.0.0.1:8080/_local/dead-letters?function=streak-processor').then(r=>r.text()).then(console.log)"
```

Use `function=challenge-processor` or `function=analytics-aggregator` for the other consumers'
queues, and `queue=notification` for the Notification worker's.

Each message shows the event ID, type, correlation ID, the error code (`InvalidEvent` for an event
that can never succeed, `200` for a consumer that kept failing, `Timeout`) and the reason. In AWS the
same messages are in the `streak-processor-dlq`, `challenge-processor-dlq`,
`analytics-aggregator-dlq` and `notification-dlq` SQS queues.

**Follow one click:** copy the `X-Correlation-ID` of a request from the browser's developer tools.
In Grafana, **Explore**, Loki, query
`{service_name=~"tracking|challenge|insight|event-dispatcher|streak-processor|challenge-processor|analytics-aggregator"} | correlationId="<id>"`.
You see the request, the delivery and the processing. Jaeger shows the same steps in one trace.

**Local limitations:** the local bus keeps pending retries in memory, so restarting
`event-dispatcher` drops them. ElasticMQ keeps the dead-letter queue in memory, so restarting it
empties the queue. In AWS both are durable.

## Cloud deployment

The same code runs in AWS, deployed by the CDK app in [`infra/aws/`](infra/aws/) as seven stacks:
Registry, Network, Data, Eventing, Services, Frontend and Monitoring. The deployed app is served by
the ALB over HTTP: its API rules reach the services, and a small nginx task serves the static build
from a private S3 bucket. CloudFront over HTTPS stays the production target, one switch away
(`-c edge=cloudfront`, system design D36).
- [Deployment guide](docs/deployment/aws.md): prerequisites, deploy, verify, the alarms, teardown and
  troubleshooting.
- [Network diagram](docs/architecture/aws-architecture.drawio): the three subnet tiers, routing,
  gateway endpoints, security groups and NACLs.
- [Deployed configuration](docs/deployment/cloud-deployment.md): each AWS component with its console
  screenshot and key settings.
- [Screenshots](docs/deployment/screenshots/README.md) of a deployment in the AWS console.
- [Demo recording](https://drive.google.com/drive/folders/1QeiOpMDrS7UDgWXSfog9AczA3R8vySV7?usp=sharing): the running app and the AWS console, in two parts
  ([details](#demo-recording)).

```sh
npm run deploy -w @teampulse/aws    # build, push and deploy everything (about 30-40 minutes the first time)
npm run verify -w @teampulse/aws    # check the deployment end to end
npm run destroy -w @teampulse/aws   # remove it, then report anything left behind
```

Every piece of the local stack stands in for an AWS service:

| AWS | Local stand-in |
|---|---|
| S3, served by the ALB's site proxy (CloudFront in the production target) | `nginx` serves the static build at `/` |
| ALB path routing | The same `nginx`, proxying `/api/<service>/*` |
| ECS Fargate + Service Connect | Compose services with Compose DNS |
| RDS PostgreSQL | `postgres`, with one database and login per service |
| DynamoDB | DynamoDB Local |
| EventBridge rules, Lambda and the scheduled rule | `event-dispatcher` |
| SQS | ElasticMQ |
| Secrets Manager | `secrets-init`: generated secret files in per-consumer volumes |
| CloudWatch Logs and tracing | OTel Collector to Loki and Jaeger, viewed in Grafana |

**Cost and policy.** A running deployment costs about $3.3–3.8 a day: the load balancer, the Fargate
tasks, RDS and public IPv4 addresses. TeamPulse is deployed for testing and the demo recording, then
destroyed. Nothing is left running.

## Develop

Developers also need the .NET SDK pinned in [`backend/global.json`](backend/global.json) and the
Node.js version in [`.nvmrc`](.nvmrc).

```bash
# .NET: run from backend/. The Identity, Habit, Tracking and Challenge integration tests start
# Postgres (and, for Tracking and Challenge, DynamoDB Local) containers with Testcontainers,
# Insight's start DynamoDB Local, and the Notification tests start DynamoDB Local and ElasticMQ,
# so Docker must be reachable.
cd backend && dotnet test

# Node workspaces: run from the repository root. The streak and challenge processors' and the
# analytics aggregator's integration tests start DynamoDB Local with testcontainers, so Docker must
# be reachable here too.
npm ci
npm run build
npm run lint
npm test
```

The component library has a preview page: run `npm run start -w @teampulse/ui-components` and open
<http://localhost:3333>.
