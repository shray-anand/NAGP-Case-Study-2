# Research: Habits and Activity Logging

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

Versions were checked on 2026-11-28 against nuget.org. The rule from slice 2 still applies: a pin
must be a stable release at least two weeks old.

## R1. New pins

| Component | Pin | Notes |
|---|---|---|
| `AWSSDK.EventBridge` | `4.0.101.12` (2026-11-10) | The outbox publisher's `PutEvents` client (R4, R5). `4.1.0` (2026-11-12) starts a new minor line with a new `AWSSDK.Core` and is only just two weeks old. `4.1.0.1` and later are too new. `AWSSDK.Core` comes in transitively. To confirm at implementation: it resolves without a direct pin under warnings-as-errors |
| `Testcontainers.PostgreSql` | `4.16.0` (unchanged) | Moves from the Identity test project to `TeamPulse.BuildingBlocks.Testing`, because three test projects now need a Postgres (R15) |

Nothing else is new. EF Core, Npgsql, `openapi-typescript` and the test stack are slice 3's pins.
The Tracking → Habit call uses `HttpClient` from the shared framework, with no resilience package
(R10).

**Sources:**
- [AWSSDK.EventBridge on nuget.org](https://www.nuget.org/packages/AWSSDK.EventBridge)
- [EventBridge `PutEvents` API reference](https://docs.aws.amazon.com/eventbridge/latest/APIReference/API_PutEvents.html)

## R2. Shared application plumbing moves to BuildingBlocks

- **Decision:** move Identity's `Result<T>`, `Failure`, `FailureKind`, `FieldErrors`, `PageRequest`
  and the failure-to-ProblemDetails mapping (`FailureResults`) into `TeamPulse.BuildingBlocks`,
  under an `Application/` folder (namespace `TeamPulse.BuildingBlocks.Application`). Identity
  switches to them without changing behaviour.
  - **Two new failure kinds:** `Forbidden` (403: a teammate trying to change or log against a
    shared habit) and `Unavailable` (503: Event Tracking can't reach Habit). The mapping writes the
    same ProblemDetails shape as today, with `correlationId` and `traceId`.
  - **Stays per service:** `DomainException`, `DomainRule` and the `Text` trimming helper. System
    design section 3.1 lets `Domain/` reference only the base class library, so domain code
    can't use a shared library.
- **Rationale:** section 7's rule is that code moves into a library when a second service needs
  it. Habit and Event Tracking both need the same handler result and error mapping, and three
  copies would drift apart. These are plumbing types with no business data, so they don't break
  the "no shared domain types or DTOs" rule (D17).
- **Alternatives considered:**
  - **Copy the types into each service:** three copies of the mapping that decides which status a
    failure gets.
  - **Exceptions instead of results:** section 3.1 says handlers return results.

## R3. Outbox: recording events

- **Decision:** the outbox lives in `TeamPulse.BuildingBlocks.Persistence` (system design D20, added
  by this plan). `EventEnvelope<TData>` lives in `TeamPulse.BuildingBlocks/Contracts`, as D17
  says.
  - **Table:** each publishing service maps `outbox_messages` into its own `DbContext` with
    `modelBuilder.AddTeamPulseOutbox()`, so the outbox shares the service's database, credentials
    and transactions ([data model](data-model.md) section 3). Migrations create it like any other
    table.
  - **Recording:** `IOutbox.Add(string detailType, int schemaVersion, object data)` builds the
    envelope:
    - `eventId`: UUIDv7, which also becomes the row's primary key
    - `occurredAt`: the service's `TimeProvider` at recording time
    - `correlationId`: `CorrelationId.Current`
    - `traceparent`: from `Activity.Current`
    - `data`: serialized with the web defaults (camelCase, nulls written)

    It adds the row to the change tracker. The service's unit of work saves the aggregate and
    the outbox rows in one `SaveChangesAsync` call, which is one transaction (FR-022).
  - **Domain events to integration events:** aggregates raise domain events (`HabitCreated`,
    `HabitCompleted`, `HabitArchived`, `ActivityEntryChanged`). Each service's unit of work drains
    them before saving and calls an `Application/` mapper, which turns each one into its
    integration-event `data` record and `IOutbox.Add` (section 3.1). The `data` records belong to
    the service (D17).
  - **After commit:** the unit of work signals the publisher (R4), so a new event goes out without
    waiting for the next poll.
- **Rationale:**
  - The service's own transaction is the only way to guarantee "stored with its change" without a
    distributed transaction (D10, Principle IV).
  - Building the envelope at recording time captures the request's correlation ID and trace while
    they still exist. The publisher later runs in the background, outside the request (FR-027).
- **Alternatives considered:**
  - **EF Core `SaveChanges` interceptor that adds outbox rows:** hides the event mapping in
    infrastructure, and the mapping is an application decision.
  - **A separate outbox schema or database:** a second connection can't share the transaction.
  - **Storing `data` only and building the envelope at publish time:** loses the request's
    correlation ID and trace.

## R4. Outbox: publishing

- **Decision:** `OutboxPublisher<TContext>`, a `BackgroundService` in Persistence, registered by
  `AddTeamPulseOutbox<TContext>()`.
  - **Loop:** wait for the after-commit signal or the poll interval (`Outbox__PollIntervalMs`,
    default 2000). Then, in a transaction:
    1. `SELECT … FROM outbox_messages WHERE published_at IS NULL AND next_attempt_at <= now
       ORDER BY id LIMIT 10 FOR UPDATE SKIP LOCKED`.
    2. One `PutEvents` call with up to 10 entries (EventBridge's limit per call). Each entry has
       `Source = teampulse.<service>`, `DetailType`, `Detail` set to the stored envelope JSON
       verbatim, `EventBusName` from config, and `Time = occurredAt`.
    3. For each result: success sets `published_at`. A failed entry increments `attempts`, sets
       `last_error` to the error code only and pushes `next_attempt_at` back by
       `min(2^attempts, 30)` seconds. If the call itself fails (bus down, timeout), every row in
       the batch is treated as failed.
    4. Commit. If the batch was full, loop again at once.
  - **Two tasks:** `SKIP LOCKED` lets two ECS tasks, or a restarting and a starting task, publish
    side by side without sending the same row twice in normal operation.
  - **At least once:** a crash after `PutEvents` succeeds but before the commit leaves the row
    unpublished, so it is sent again with the **same** envelope and `eventId` (FR-024, spec edge
    case "Event published twice"). Consumers in slices 5 to 8 deduplicate on `eventId`
    (Principle IV).
  - **Retention:** every 10 minutes the publisher deletes up to 500 rows published more than 7
    days ago. That keeps the table small without another job.
  - **Timeouts:** `PutEvents` has a 5 s timeout, so a hung bus can't hold the row locks for long.
- **Timing against the success criteria:**
  - **SC-004:** the after-commit signal publishes within milliseconds. The poll is a safety net
    for a signal lost to a restart, so an event reaches the bus well within 10 s.
  - **SC-005:** the backoff is capped at 30 s, so once the bus is back, every waiting row is
    retried within 30 s plus one poll. 10-entry batches in a tight loop clear a 2-minute backlog
    in seconds. Rows survive restarts, because they are in Postgres.
- **Rationale:** polling with `SKIP LOCKED` is the standard outbox relay for one database. It
  needs no extra infrastructure and works the same locally and on ECS.
- **Alternatives considered:**
  - **Postgres `LISTEN/NOTIFY`:** only wakes the publisher, which the in-process signal already
    does for local commits, and it needs a dedicated connection.
  - **A lease column instead of row locks:** avoids holding a transaction during the HTTP call,
    but adds lease expiry logic. With a 5 s timeout and batches of 10, the transaction is short.
  - **Logical replication or Debezium:** a whole new piece of infrastructure.
  - **Publishing inline after commit with no table:** loses events when the process dies (D10).

## R5. EventBridge client and the local endpoint

- **Decision:** `IEventBusClient`, a one-method port (`PutEventsAsync(entries)`), lives in
  Persistence. Its production implementation wraps `IAmazonEventBridge`.
  - **Settings** (`Events__*`, [data model](data-model.md) section 7):
    - `Events__BusName` defaults to `teampulse`.
    - `Events__ServiceUrl` is set only locally (`http://event-dispatcher:8080`).
    - The region comes from the standard `AWS_REGION` variable.
  - **Credentials:** when `Events__ServiceUrl` is set, the client uses `AnonymousAWSCredentials`.
    The local dispatcher doesn't check signatures, so no fake key appears in Compose or in a
    secret. In AWS the default chain picks up the ECS task role, which has `events:PutEvents` on
    the bus (system design section 9.2).
  - **Source:** `teampulse.<service name>` from the service descriptor, so it is `teampulse.habit`
    or `teampulse.tracking` (section 4.3). Nobody configures it, so it can't drift.
  - **Startup:** `Events__BusName` is validated at start. The bus being unreachable doesn't stop
    the service, because the outbox retries.
- **Rationale:** the same SDK code runs against the dispatcher and EventBridge. Only the endpoint
  changes (D4, Principle V). The port lets tests swap in a recording fake that can be made to fail
  (R15).
- **Alternatives considered:**
  - **Hand-written `PutEvents` over `HttpClient`:** request signing for AWS would be our own code.
  - **Static dummy keys locally:** look like committed credentials and trip secret scanners.

## R6. Event contracts and the activity type list

- **Decision:**
  - **One schema file per event:** `contracts/events/habit-created.schema.json`,
    `habit-archived.schema.json`, `habit-completed.schema.json` and
    `activity-logged.schema.json`.
    - Each file describes the event's `data` object. The envelope keeps its own
      `envelope.schema.json`.
    - Each carries `x-source`, `x-detail-type` and `x-schema-version`, so source, detail-type and
      payload are documented together (Principle III).
    - Each sets `additionalProperties: false`, so a free-text field can't slip in unnoticed
      (FR-025).
    - Every event in this slice has schema version `1`.
  - **The activity type list:** the canonical definition is the `ActivityType` schema in
    `contracts/openapi/habit.yaml`, because Habit owns habits and their type (FR-002). Every
    copy is checked against it by a test:
    - the enums in `tracking.yaml` and in the event schemas
    - the C# `ActivityType` value objects in Habit and Event Tracking
    - the app's types, generated from `habit.yaml`, and its label map, a
      `Record<ActivityType, string>`, which fails to compile when a type is missing
  - **Schema checks in .NET tests:** `ContractSchema` gains `LoadEventSchema(name)`. It wraps the
    JSON Schema file into an in-memory OpenAPI 3.1 document under `components/schemas` and reuses
    the existing shape checker, because OpenAPI 3.1 schemas are JSON Schema 2020-12. The event
    files therefore stay self-contained, with no `$ref` between files. To confirm at
    implementation: Microsoft.OpenApi 2.13 keeps `x-` keywords and `format: date` under 3.1.
  - **Routing:** `contracts/events/routing.json` stays empty in this slice. Rules arrive with
    their consumers in slice 5 (spec assumption).
- **Rationale:** describing only `data` per file avoids cross-file `$ref` resolution, which the
  checker doesn't support, and the envelope schema already exists. One canonical list with tested
  copies is the practical form of "defined once" across C#, YAML, JSON Schema and TypeScript.
- **Alternatives considered:**
  - **One schema per event that includes the envelope through `$ref`:** needs a resolver across
    files in .NET and Node.
  - **A JSON Schema validator package:** a new dependency for what `ContractSchema` already does
    (slice 3, R13).
  - **An activity types endpoint:** a runtime call for a list that changes only with a release.

## R7. Habit domain model

- **Decision:** a `Habit` aggregate in `Domain/Habits/`.
  - **Value objects:** `HabitName` (trimmed, 1–80 characters), `HabitDescription` (trimmed, 0–500
    characters, empty means none), `ActivityType`, `Visibility` (`private`, `team-shared`) and
    `HabitStatus` (`active`, `completed`, `archived`).
  - **Factory and methods:**
    - `Habit.Create(owner, team, name, description, type, visibility, now)` raises
      `HabitCreated`.
    - `Edit(name, description, visibility)` is allowed while active or completed. There is no
      method that changes the activity type (FR-004).
    - `Complete(today)` is allowed only from active. It sets `completed_on` and raises
      `HabitCompleted`.
    - `Archive(now)` is allowed from active or completed. It sets `archived_at` and raises
      `HabitArchived`.
    - Repeating the current status is a no-op with no event.
    - Anything else throws `DomainException(DomainRule.InvalidTransition)`, which maps to `409`.
  - **Ownership:** handlers load through `IHabitRepository.FindAsync(id)` and decide in one place,
    `HabitAccess`:
    - **Owner:** full access.
    - **Teammate:** the habit is `team-shared`, active or completed, and its `team_id` is the caller's
      `team_id`. Read-only. Writes return `403`.
    - **Anyone else:** `404` (FR-013).

    The caller's role is never consulted, so managing a team grants nothing (FR-012).
  - **Active-habit limit (FR-008):** creation takes `pg_advisory_xact_lock(hashtextextended('habit-owner:' || owner_id, 0))`,
    counts the owner's active habits, and refuses the 51st with `409`. The lock is per owner and
    lasts one short transaction.
  - **Concurrent changes:** the `habits` row uses Postgres `xmin` as a concurrency token. A losing
    concurrent change (complete versus archive, for example) gets
    `DbUpdateConcurrencyException`, which maps to `409` "This habit changed. Reload and try
    again".
- **Rationale:** the transitions and the immutable activity type are the invariants worth
  protecting (section 3.1). One access function makes the privacy rule testable in isolation and
  impossible to skip in a new handler.
- **Alternatives considered:**
  - **A check constraint on the active count:** Postgres can't express a count across rows in a
    constraint. A trigger would hide the rule.
  - **Accepting a rare 51st habit under a race:** the spec states "at most 50", and the lock costs
    one statement.
  - **`SERIALIZABLE` isolation:** needs retry handling around every write.

## R8. Habit API shape

- **Decision:** six operations under `/api/habits`. The full contract is
  [`contracts/openapi/habit.yaml`](../../contracts/openapi/habit.yaml).

  | Operation | Purpose |
  |---|---|
  | `GET /api/habits` | Own habits, paged: `q` (name contains, case-insensitive), `activityType`, `status` (repeatable; default `active` + `completed`). Newest first (FR-007) |
  | `POST /api/habits` | Create (FR-001 to FR-003, FR-008, FR-009). `201` with `Location` |
  | `GET /api/habits/{habitId}` | One habit, for its owner or a teammate (FR-010, FR-011) |
  | `PUT /api/habits/{habitId}` | Edit name, description and visibility (FR-004) |
  | `PUT /api/habits/{habitId}/status` | `{ "status": "completed" \| "archived" }` (FR-005, FR-006) |
  | `GET /api/habits/team` | Teammates' shared habits, paged, `q` and `activityType` filters. The caller's own habits are excluded (US5) |

  - **`Habit` response:** `id`, `name`, `description`, `activityType`, `visibility`, `status`,
    `createdAt`, `completedOn`, `archivedAt` and `ownedByCaller`. There's no owner identifier in
    any response (FR-011). `ownedByCaller` tells the app which controls to show and tells Event
    Tracking whether the caller may log (R10).
  - **`TeamHabit` response:** `id`, `name`, `description`, `activityType`, `status`.
  - **Activity type on edit:** `PUT /api/habits/{habitId}` accepts an optional `activityType`. If
    it is present and differs, the response is `400` with
    `errors.activityType = ["The activity type can't be changed."]` (US1-4). An equal value is
    ignored, so the app can send the whole object back.
  - **Status values:** `active` is not accepted in the status body (`400`), because nothing returns
    to active.
  - **Access:** every operation needs a signed-in caller of any role. Slice 2's fallback policy
    already requires that. No operation takes a user identifier.
  - **Lists:** slice 3's `PagedResponse<T>` and paging parameters (`page` from 1, `pageSize` 20,
    maximum 100), and its rule that query parameters bind as strings and are validated by hand.
    `{habitId}` has a `guid` route constraint, so `/api/habits/team` never matches it.
  - **Status codes:**
    - `201`: creation
    - `400`: validation
    - `403`: a teammate writing to a shared habit
    - `404`: unknown or unreadable habit
    - `409`: a transition that isn't allowed, editing an archived habit, the active-habit limit, a
      concurrent change
- **Alternatives considered:**
  - **`POST /habits/{id}/complete` and `/archive`:** two operations for one state machine.
    Identity already uses `PUT …/status`.
  - **`PATCH` with JSON Merge Patch:** partial updates make the "activity type can't change" and
    "description cleared or not sent" cases ambiguous.
  - **Returning an `ownerId` to the owner only:** two shapes behind one operation, and the app
    doesn't need it.

## R9. Event Tracking domain model

- **Decision:** an `ActivityEntry` aggregate in `Domain/Entries/`.
  - **Fields:** owner, team, habit, activity type, `activity_date` (a calendar date), `status`
    (`done`, `missed`), `previous_status` and `updated_at`.
  - **Factory and method:**
    - `ActivityEntry.Log(owner, team, habit, type, date, status, now)` creates an entry with no
      previous status and raises `ActivityEntryChanged`.
    - `ChangeStatus(status, now)` sets `previous_status` to the old status, raises
      `ActivityEntryChanged` and returns `true`. When the status is the same, it changes nothing,
      raises nothing and returns `false` (FR-016, US2-3).
  - **One per habit per day:** a unique index on `(habit_id, activity_date)`. The handler:
    1. Loads the entry for `(habit, date)`.
    2. Creates it or calls `ChangeStatus`.
    3. Saves. A unique violation means a concurrent first log won, and so does an `xmin` conflict.
       Either way the handler retries the whole use case once, and the retry finds the entry and
       updates it or does nothing (spec edge case "One entry per habit per day").
  - **Previous status in the event:** `ActivityLogged.previousStatus` is `null` for a new entry,
    and otherwise the status before this change. Aggregators can reverse the old count with it
    (section 4.3).
  - **Logging window:** the pure policy `LoggingWindow.Check(date, habitCreatedAt, utcToday)`,
    described in R12.
- **Rationale:** the "one per day", "previous status" and "no-op on the same status" rules are
  exactly the aggregate's invariants. Section 3.1 also wants streak rules beside them in slice 5.
- **Alternatives considered:**
  - **Raw `INSERT … ON CONFLICT DO UPDATE`:** atomic, but it bypasses the aggregate. The no-op
    rule and the event decision would move into SQL.
  - **An append-only log of every status change:** history nobody asked for. The latest status plus
    `previousStatus` is what the consumers need.

## R10. The Tracking → Habit call

- **Decision:** a typed `HabitClient` in `Infrastructure/Habits/`, registered with
  `AddHttpClient`, so slice 2's `CorrelationHandler` and HTTP tracing apply automatically.
  - **Request:** `GET {HabitApi__BaseUrl}/api/habits/{habitId}`, forwarding the caller's
    `Authorization` header unchanged (section 4.2, FR-035). Habit applies its own access rules to
    the caller (R7).
  - **Fields read:** `ownedByCaller`, `status`, `activityType` and `createdAt`. Tracking declares
    only these in its own DTO (D17).
  - **Outcomes** (the port `IHabitLookup` returns a result, never an HTTP type):

    | Habit answers | Tracking answers |
    |---|---|
    | `200`, `ownedByCaller` true, `active` | Proceeds with Habit's `activityType` (FR-017) |
    | `200`, `ownedByCaller` false | `403`: "Only the habit's owner can log it" (US2-6) |
    | `200`, `completed` or `archived` | `409`: "This habit is no longer active" (US2-5) |
    | `404` | `404` |
    | `401` | `401` (the token expired between the two checks) |
    | Timeout, connection error or `5xx` | `503`: "Couldn't check the habit right now. Try again." Nothing is stored (US2-7) |

  - **Timeout:** `HabitApi__TimeoutMs`, default 3000. Slice 2's resilience defaults aren't used,
    and there are no retries. The member's own retry is the retry, and a hidden retry would
    double the wait behind a 2 s target (SC-003).
  - **Logs:** a failed lookup logs `habit_lookup_failed` with `habitId` and the failure kind
    (`timeout`, `unreachable`, `status_5xx`), never the token.
- **Rationale:** forwarding the member's token keeps one place, Habit, deciding who may see a
  habit. It's the first real use of an Identity session by a second service (slice 3, SC-004).
- **Alternatives considered:**
  - **A service-to-service token:** Habit would have to trust Tracking's claim about the caller.
    That's a second authorization path.
  - **A local habit projection from `HabitCreated` events:** eventually consistent. A habit
    created a second ago couldn't be logged yet, and the system design chose the synchronous call.
  - **Polly retries through `Microsoft.Extensions.Http.Resilience`:** a new package, and retries
    are unwanted here (above).

## R11. Event Tracking API shape

- **Decision:** two operations under `/api/tracking`. The full contract is
  [`contracts/openapi/tracking.yaml`](../../contracts/openapi/tracking.yaml).

  | Operation | Purpose |
  |---|---|
  | `PUT /api/tracking/habits/{habitId}/entries/{activityDate}` | Log or change one day: body `{ "status": "done" \| "missed" }`. `201` when created, `200` when changed or unchanged (FR-014 to FR-017) |
  | `GET /api/tracking/entries` | Own entries, paged, filtered by `habitId`, `activityType`, `status`, `from` and `to` (dates). The range defaults to the last 30 days and allows at most 366 days counting both ends. Newest day first, then by habit (FR-019) |

  - **`ActivityEntry` response:** `id`, `habitId`, `activityType`, `activityDate`, `status`,
    `previousStatus` and `updatedAt`. There's no habit name, because Event Tracking doesn't hold
    one and must not copy it. The app joins entries with the member's own habit list for names
    (R13).
  - **`PUT` on the natural key** `(habit, day)` makes repeating a request safe and expresses "one
    entry per habit per day" in the URL. The system design's sequence diagram (section 4.4)
    showed `POST /api/tracking/activities`. This plan updates the diagram, and no decision
    changes.
  - **Privacy:** the list always filters by the caller's `sub`. A `habitId` belonging to someone
    else simply matches nothing. There is no operation that takes a user identifier (FR-020).
  - **`activityDate` format:** `YYYY-MM-DD`, bound as a string and parsed by hand, so a malformed
    date is a field-level `400` and not a bare binding error. The same applies to `from` and `to`.
  - **Status codes:** `201`, `200`, `400`, `401`, `403`, `404`, `409` and `503`, as in R10.
  - **Streak reads:** not in this slice. `tracking-streaks` is filled by `streak-processor` in
    slice 5 (spec assumption).
- **Alternatives considered:**
  - **`POST /api/tracking/activities` returning 201 or 200:** not idempotent, and the client must
    remember which entry exists.
  - **A `PATCH` on an entry ID:** the client would need the entry ID before the first log.

## R12. Calendar days and the logging window

- **Decision:**
  - **Day:** an entry's day is a calendar date chosen by the app from the device's local date
    (`YYYY-MM-DD`). It's stored as Postgres `date`. No time zone is stored or inferred.
  - **What the service accepts** (`LoggingWindow`, a pure function with `utcToday` from
    `TimeProvider`):
    - The date is no later than `utcToday + 1`. Every time zone's "today" is within one day of UTC
      (UTC−12 to UTC+14).
    - The date is no earlier than `utcToday − 8`, which is 7 days before the earliest local
      "today".
    - The date is no earlier than the UTC date of `habit.createdAt` minus 1, which is the earliest
      local date the habit could have been created on.
    - Otherwise `400` with `errors.activityDate`: "You can log today and the previous 7 days, from
      the day the habit was created."
  - **What the app enforces:** the exact rule from the device's local date (FR-015): today and the
    7 days before, not before the local date of `createdAt`. The app only offers those days.
  - **Completion date:** `completed_on` is the server's UTC date. It is informational only and no
    rule depends on it.
  - **Tests:** `FixedTimeProvider` from slice 2 pins `utcToday` in unit and integration tests.
- **Rationale:** without a per-user time zone setting, the server can only bound the window
  tolerantly. Through the API, a member can log up to two days outside their own window at either
  end: two days ahead at UTC−12, nine days back at UTC+14, and one day before the habit's local
  creation date. It is only ever their own private data, and the app never offers those days
  (FR-015). Storing a
  time zone per user would need an Identity change and a settings page for no requirement.
- **Alternatives considered:**
  - **The client sends its UTC offset:** the client already chooses the date. An offset adds a
    field without adding trust.
  - **A strict UTC window:** members east or west of UTC couldn't log their own "today" for part
    of each day.

## R13. The app

- **Decision:**
  - **Routes** (all in `(app)`, so slice 3's guard applies):

    | Route | Content |
    |---|---|
    | `/habits` | Own habits with search, type and status filters, plus "New habit" |
    | `/habits/new` | Create form |
    | `/habits/[habitId]` | Detail: edit, complete, archive, and a 7-day strip to log done or missed |
    | `/habits/team` | Teammates' shared habits |
    | `/habits/history` | Activity history with type, status, habit and date-range filters |

    Details are in [contracts/web-routes.md](contracts/web-routes.md).
  - **Dashboard:** lists active habits with today's status and done and missed buttons, and the
    existing `tp-progress-ring` shows done today out of active habits (FR-029). It replaces the
    "Weekly goal progress" placeholder.
  - **Navigation:** "Habits" is added for every role (FR-028).
  - **API types:** the `generate` script also runs `openapi-typescript` for `habit.yaml` and
    `tracking.yaml`. `client.ts` gains `habitApi` and `trackingApi` over the existing `request()`.
  - **503 handling:** `ApiProblem` exposes `isUnavailable`. The day controls show "Couldn't save.
    Try again" with a retry button (FR-031).
  - **Filters (FR-030):** each page keeps its filters in `$state` and derives the request from them
    with `$derived`. A change, debounced by 250 ms for the text search, calls
    `goto(url, { replace: true, reset: false })` (slice 3 R15). The page reads its initial state
    from `page.url.searchParams`, so a reload restores the view.
  - **Habit names in history:** the history page loads the member's habits in every status
    (`status=active&status=completed&status=archived`, every page) once, and maps `habitId` to a
    name. The habit filter's options come from the same list.
  - **Dates:** a small `dates.ts` turns a local `Date` into `YYYY-MM-DD` and builds the 7-day
    window, with unit tests around midnight and month ends.
  - **Optimistic UI:** none. Each control waits for the response, which SC-003 keeps under 2 s,
    and then shows the stored status.
- **Rationale:** these are the system design's routes (section 8) with sub-routes, and the same
  runes, guard and client patterns as slice 3.
- **Alternatives considered:**
  - **A modal create form on `/habits`:** a separate route is simpler to test and to link from the
    dashboard's empty state.
  - **A history endpoint that returns names:** Event Tracking would need to copy habit names
    (rejected in R11).

## R14. New library components

- **Decision:** two components in `@teampulse/ui-components` (FR-032), documented in
  [contracts/ui-components.md](contracts/ui-components.md):
  - **`<tp-status-badge>`:** `status` (`done`, `missed`, `unlogged`, `active`, `completed`,
    `archived`) and an optional `label`. It shows text and colour, never colour alone.
  - **`<tp-habit-card>`:** `heading`, `activity-type`, `visibility` and `status`, plus a default
    slot for actions. It's used by `/habits`, `/habits/team` and the dashboard.
  - **Tokens:** status colour tokens (`--tp-color-status-*`) are added to `tokens.css`. The
    existing contrast test covers them at WCAG AA against the surface tokens.
- **Rationale:** the habit card and the status badge appear on three pages. The constitution puts
  reusable UI and tokens in the library.
- **Alternatives considered:**
  - **Svelte components in the app:** reusable UI would live outside the governed library.
  - **A `tp-week-strip` component:** used on one page only, so it stays in the app for now.

## R15. Testing

- **Decision:**
  - **Postgres for tests:** slice 3's `PostgresFixture` moves to `BuildingBlocks.Testing` as
    `PostgresContainerFixture` (one container per test assembly) and `TestDatabase.CreateAsync()`
    (one database per test class). Identity, Habit and Tracking tests all use it.
  - **Fake bus:** `RecordingEventBus`, an `IEventBusClient` in `BuildingBlocks.Testing`. It
    records every entry, can fail every call or individual entries, and can be switched back.
    `HabitFactory` and `TrackingFactory` replace the real client with it.
  - **Outbox tests** (Habit integration tests, against Postgres):
    - **The event is stored with its change:** a change and its row commit together. A failed save
      leaves neither.
    - **Timing:** with the bus healthy, the event is published within 10 s (SC-004).
    - **Bus outage:** the bus fails for a period while changes continue. All the events are
      published after it recovers. The test shortens `Outbox__PollIntervalMs` and the backoff cap
      through settings (SC-005).
    - **Restart:** dispose the factory with unpublished rows, start a new one on the same
      database, and every row is published with its original `eventId` (SC-005).
    - **Two publishers:** two factories on one database never send the same row twice while both
      are healthy.
  - **Event contract tests (FR-026):** every recorded entry's `Detail` is checked against
    `envelope.schema.json` and its event schema (R6). `Source` and `DetailType` must match the
    schema's `x-source` and `x-detail-type`.
  - **The Habit lookup in Tracking tests:** `FakeHabitApi`, a primary `HttpMessageHandler`, returns
    scripted answers per habit ID, records the forwarded `Authorization` header and can time out.
    The real call between the two services runs under Compose in the `habits` smoke check. One
    test project can't host both services, because both define the top-level `Program` type.
  - **Privacy matrix (FR-034, SC-006):**
    - **`HabitAccessMatrixTests`:** owner, teammate, other-team member, a manager whose managed
      team is the owner's team but who belongs elsewhere, and an administrator from another team,
      × a private, a shared and an archived shared habit, × read, list, edit, status and
      team-list. Each cell has its expected status, and the lists must not contain the habit.
    - **`EntryPrivacyTests`:** another member's entries never appear under any filter, including
      `habitId` set to the other member's habit.
    - **Endpoint enumeration:** each service reads its `EndpointDataSource` and asserts that every
      endpoint under its prefix requires authorization and that no route or query parameter is
      named `userId` or `ownerId`.
  - **Log and event privacy (SC-007):** the factories capture logs (as slice 3's `IdentityFactory`
    does). Their helpers record every habit name, description and token a test uses. Disposal
    fails the class if any captured log entry or recorded event contains one of them.
  - **Unit tests (no host, no database):**
    - `Habit` transitions and edits, `HabitName`, `HabitDescription`, `ActivityType` and
      `Visibility`
    - `HabitAccess`
    - `ActivityEntry` (new, change, no-op, previous status)
    - `LoggingWindow`, including the UTC edges
    - the outbox backoff and envelope building
    - `FailureResults` for the two new kinds
  - **Contract tests:** slice 2's comparer and slice 3's `ContractSchema` for both services. Every
    integration test that reads a body checks its shape.
  - **App:** Vitest for `dates.ts`, the filter and URL round trip, the history name join, the
    dashboard progress count and the 503 retry message.
  - **Library:** `@stencil/vitest` specs for the two components.
  - **Smoke checks:**
    - **`habits`** (part of `all`), through the gateway:
      1. Two users in `Smoke Checks` create a private and a shared habit with names marked
         `smoke-habit-<random>`.
      2. One logs done, then missed, then completes the habit. The other sees only the shared
         habit and gets `403` logging against it.
      3. Each step sends its own `X-Correlation-ID`. The check reads the dispatcher's recent
         events (R17) for `HabitCreated`, `ActivityLogged` (with `previousStatus: "done"` on the
         second log) and `HabitCompleted`, each within 10 s.
      4. It asserts that no event contains a marked name, and that Loki has no entry containing
         one.
    - **`habits-load`** (named only, like `signin-load`): 50 users log a day at once. It reports
      the p95 and fails above 2 s (SC-003).
- **Rationale:** the risky behaviour is in Postgres (locks, the unique index, `xmin`, `SKIP LOCKED`)
  and in the outbox timing, so both are tested against a real database with a controllable bus.
- **Alternatives considered:**
  - **The real dispatcher in .NET tests:** a Node process in the test run. The fake bus also
    allows failure injection.
  - **An `extern alias` to host Habit and Tracking in one test project:** brittle build setup for
    a path the smoke check covers end to end.

## R16. Logging and signals

- **Decision:** new log events ([data model](data-model.md) section 6). Every entry identifies
  people and habits only by opaque ID. None carries a habit name, a description or a token
  (FR-036). None carries an activity type, a visibility or a status either. Next to the
  request's `callerId`, those would be an individual's wellness details, which constitution
  Principle I keeps out of logs. It allows categorical fields only in event payloads.
  - **Habit:** `habit_created`, `habit_updated`, `habit_status_changed`, each with `habitId`
    only.
  - **Tracking:** `activity_logged` (`activityId`, `habitId`, and `changed` true or false) and
    `habit_lookup_failed` (Warning).
  - **Outbox (shared):** `event_published` (Debug: `eventId`, `detailType`, `correlationId`) and
    `event_publish_failed` (Warning: `eventId`, `detailType`, `errorCode`, `attempts`). A failed
    `PutEvents` call logs one Warning per batch, not one per row.
  - **Tracing:** the publisher starts one `outbox publish` span per batch, of kind `Producer`, in
    the `TeamPulse.Outbox` activity source. It links to every row's stored `traceparent`. The
    envelope keeps the request's `traceparent`, so consumers in slice 5 continue the member's
    trace (FR-027). The AWS SDK's HTTP call shows up under the span through the existing
    `HttpClient` instrumentation.
- **Rationale:** the publish-failure Warning is countable later by a CloudWatch metric filter, and
  `event_published` at Debug keeps a busy log quiet by default. Request logs already carry
  `callerId` through `TeamPulseAuthMiddleware` (D19).
- **Alternatives considered:**
  - **Logging the event `data`:** carries user and team IDs that have no use in logs.
  - **A metric instead of the Warning:** no metrics pipeline exists locally. CloudWatch filters
    work on logs.

## R17. Local stack changes

- **Decision:**
  - **Compose:** `habit` and `tracking` get the database settings, as Identity has them,
    `Events__ServiceUrl=http://event-dispatcher:8080` and `AWS_REGION=us-east-1`. `tracking`
    also gets `HabitApi__BaseUrl=http://habit:8080`.
    - Both now depend on `postgres` being healthy, because migrations run at startup.
    - Neither depends on `event-dispatcher` or on each other, because the outbox retries and the
      lookup degrades to `503`.
    - `secrets-init` already generates their `Database__Password` files (slice 2), and
      `01-service-databases.sh` already creates their databases and users.
  - **Dispatcher inspection endpoint:** `GET /_local/events` on the dispatcher. It returns the
    last 500 accepted entries, newest first, filtered by `correlationId` and `detailType`.
    - It's reachable only inside the Compose network, because the gateway doesn't route to the
      dispatcher.
    - The contract is [contracts/dispatcher-local-events.md](contracts/dispatcher-local-events.md).
    - The dispatcher logs only to stdout, which doesn't reach Loki, so the smoke check needs this
      endpoint to see what the bus received.
  - **`event_unrouted`:** every event in this slice matches no rule, so the dispatcher logs
    `event_unrouted` for each one. That's expected until slice 5.
- **Rationale:** the endpoint verifies the bus side of publishing with the exact `Detail` received,
  not just the service's own claim that it published.
- **Alternatives considered:**
  - **Shipping the dispatcher's logs to Loki over OTLP:** an OpenTelemetry dependency in the
    dispatcher, and the smoke check would still parse logs to rebuild events.
  - **Checking `outbox_messages.published_at` from smoke:** proves the service's view only, and
    needs the service's database password in the smoke volume.

## R18. Implementation findings

Recorded during `/speckit-implement` (2026-11-28). None of these changes a system design decision.

| # | Finding | Outcome |
|---|---|---|
| 1 | **`AWSSDK.Core` (T001).** It resolves transitively from `AWSSDK.EventBridge` 4.0.101.12, at 4.0.103, with no warning under warnings-as-errors | No direct pin |
| 2 | **Microsoft.OpenApi 2.13 under 3.1 (T017).** A component schema keeps its `x-source`, `x-detail-type` and `x-schema-version` keywords in `Extensions`, as `JsonNodeExtension`. `format: date` is kept too. The event file's `$schema` and `$id` are dropped when it is wrapped, so the wrapper has one base URI | `ContractSchema.LoadEventSchema` reads `Extensions`, falling back to `UnrecognizedKeywords`. `EventSchemaTests` cover every event file |
| 3 | **Habit namespace.** In any `TeamPulse.Habit.*` namespace the simple name `Habit` resolves to the `TeamPulse.Habit` namespace, not the aggregate (CS0118), and an alias can't fix it | The Habit API and test projects use the root namespace `TeamPulse.Habits`. Project, assembly and image names are unchanged |
| 4 | **Service project references (T002).** EF Core, Relational and Npgsql reach Habit and Tracking through `TeamPulse.BuildingBlocks.Persistence`, as for Identity | Only `Microsoft.EntityFrameworkCore.Design` (`PrivateAssets="all"`) is referenced directly |
| 5 | **Persistence depends on the core library.** The outbox needs `EventEnvelope`, `CorrelationId` and `TeamPulseServiceDescriptor` | `TeamPulse.BuildingBlocks.Persistence` references `TeamPulse.BuildingBlocks`. The core library still has no EF Core (D18, D20) |
| 6 | **503 detail.** The platform strips `detail` from every 5xx problem, which would drop R10's "Couldn't check the habit right now. Try again." | `ProblemDetailsSetup` keeps the detail of a 503 only; every other 5xx still has none. A deliberate 503 detail is a fixed, user-facing text |
| 7 | **Clock in tests.** A `FixedTimeProvider` never lets the outbox backoff expire, so a recovered bus would never be retried | The Habit and Tracking factories use `AdvancingTimeProvider`: noon UTC today, then real time. Dates stay deterministic within a run |
| 8 | **Options read in constructors.** The publisher read `IOptions<…>.Value`, and the EventBridge client was built from the options, while the host was building its hosted services. Invalid settings then failed outside startup validation, and the host's shutdown failed too | The publisher reads its options when it runs, and `EventBridgeBusClient` creates its AWS client at the first call. Invalid settings fail through `ValidateOnStart`, naming every failing setting |
| 9 | **Timestamp precision.** Postgres keeps microseconds, so a `201` response showed more digits than a later read of the same row | Handlers and the outbox take the time with `TimeProvider.GetUtcNowToMicroseconds()` (core library) |
| 10 | **Read-side queries.** The value-object conversion of the habit name blocked `ILIKE` in LINQ. The first version worked around it with raw SQL (`Database.SqlQuery<T>`) | Superseded by finding 17: LINQ over the aggregates, with the name mapped as an EF Core complex property |
| 11 | **Tracking `Text.cs` (T055).** The Tracking domain has no free-text field, so a text helper would be dead code | Not created |
| 12 | **Flaky tests found on the way.** `AuthMiddlewareTests` picked the first server span of any test host, because the listener is process-wide. `DatabaseStartupTests` waited a fixed 2 s for a host that can take longer to reach its first connection attempt | The span test filters on its own request path. The startup test waits for the first `DatabaseUnavailable` entry |
| 13 | **Docker for Testcontainers on this machine.** The WSL daemon had no TCP listener (`specs/002-identity/quickstart.md`, prerequisites) | The tests ran against a user-space forwarder from `127.0.0.1:2375` to the WSL socket, started for the session only. The daemon configuration was not changed |
| 14 | **Gateway and the bare collection path.** The gateway routed `/api/habits/` by prefix only, so `POST /api/habits` got a 301 to `/api/habits/`, which clients follow as a `GET`. The `habits` smoke check found it | `infra/local/gateway/nginx.conf` adds an exact `location = /api/habits`. The AWS routing (slice 9) must route the bare path to Habit too |
| 15 | **No raw SQL: the outbox publisher (revises R4).** The first version claimed rows with `FromSql(... FOR UPDATE SKIP LOCKED)` and deleted old rows with `ExecuteSql`, so the shared library held SQL strings and kept a transaction open during the bus call | The publisher uses EF Core only. It selects due IDs with LINQ, then leases them with one conditional `ExecuteUpdate` (`lease_id`, `leased_until`, migration `OutboxLease`). Postgres re-checks the condition on every row it waited for, so two publishers never hold the same row. No transaction spans the call. Outcomes are saved through the change tracker; old rows go with `ExecuteDelete`. A stopping publisher releases its leases; a crashed one's rows are due again after 30 s, with the same envelope (FR-024). This was R4's "lease column" alternative: it now wins because it needs no SQL and no long transaction |
| 16 | **No raw SQL: the active-habit limit (revises R7).** The first version took `pg_advisory_xact_lock` through `ExecuteSql` | `IHabitUnitOfWork.ExecuteSerializableAsync` runs the count and the insert in one EF Core transaction at `IsolationLevel.Serializable`. When Postgres refuses it (SQLSTATE 40001, or 40P01), the unit runs again from scratch, up to 5 times, with a short random wait. `IsSerializationFailure` searches the whole inner-exception chain, because EF Core wraps the error twice under load. Two simultaneous creates at 49 still leave exactly 50 |
| 17 | **Read side over the aggregates.** | `HabitQueries` and `EntryQueries` are LINQ over the `Habit` and `ActivityEntry` sets, read without tracking, mapped to the application models in memory. The habit name is an EF Core complex property (same `name` column), so `EF.Functions.ILike(h.Name.Value, ...)` translates. The other value objects keep their conversions, which equality and `Contains` already support |
| 18 | **The database initializer.** It opened an `NpgsqlConnection` itself to wait for the database | It waits with EF Core's `Database.CanConnectAsync`, which catches connection errors itself, so no error message, which could name the host or the user, reaches a log |
| 19 | **Layering inside each service (D16).** The first version kept every handler, model and port flat in `Application/`, and the endpoints and request records flat in `Api/` | `Application/Abstractions/` holds the ports (unit of work, queries, Habit lookup) and their exceptions. Each feature has `Commands/` (command record + handler), `Queries/` (query record + handler) and `Models/` (what the use cases return). `IntegrationEvents/` and `Validation/` stay separate. `Api/<Feature>/` holds the endpoints and `Api/<Feature>/Contracts/` the request and response records, mapped from the models, so the HTTP contract never depends on the application's types |
| 20 | **Rules in the aggregates (DDD).** Access and logging decisions lived in application helpers that compared strings | Both services get an `AggregateRoot` base for domain events. `Habit.AccessFor(userId, teamId)` returns the domain's `HabitAccess`; the application only maps it to 403 or 404. `ActivityEntry.Log` and `ChangeStatus` take a `TrackedHabit` value object (Habit's answer) and refuse with `NotHabitOwner`, `HabitNotActive` or `OutsideLoggingWindow`, in that order; the handler maps each rule to 403, 409 or 400 |

**Verification (T079, 2026-11-28):**
- `dotnet build`: no warnings. `dotnet test`: 597 passed, 0 failed (BuildingBlocks, Identity, Habit, Tracking and the skeleton services), after the refactor of findings 15 to 20. On this Windows machine the full parallel run sometimes timed out reaching the test containers through the WSL port relay; each project run on its own passes, and CI runs the full suite on Linux.
- `npm run build` and `npm run lint`: clean. `npm test`: the app 131, the component library 54, the dispatcher 45, all passed.
- `docker compose up -d --wait --build`: every container healthy. `smoke all`: every check passed, including `habits`.
- `smoke habits-load`: 50 day-logs at once, p50 905 ms, **p95 1168 ms**, max 1176 ms (SC-003: under 2 s). After the refactor (findings 15 to 20): `smoke all` passed again, `habits-load` p95 314 ms, and quickstart step 7 delivered every event recorded during the outage once.
- Quickstart step 7 (bus stopped): every action succeeded, `event_publish_failed` warnings carried `batchSize`, `detailType`, `errorCode: call_failed` and `attempts` only; after a Tracking restart and the dispatcher's start, every waiting event arrived, with no duplicate `eventId`.
- Quickstart step 8 (Habit stopped): `503` "Couldn't check the habit right now. Try again.", no entry stored, one `habit_lookup_failed` with `kind: unreachable`; after `start habit` the retry answered `201`.
- `dotnet ef migrations has-pending-model-changes`: no changes for Identity, Habit and Tracking.
- gitleaks v8.30.1 (`dir` mode, the 624 files git would commit): no leaks found.
