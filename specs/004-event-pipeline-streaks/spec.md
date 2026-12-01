# Feature Specification: Event Pipeline and Streaks

**Feature Branch**: `004-event-pipeline-streaks`

**Created**: 2026-11-29

**Status**: Draft

**Input**: User description: "Slice 5 of the delivery plan (docs/architecture/system-design.md
section 11): the event pipeline. Events that Habit and Event Tracking already publish through their
outboxes must now be routed and consumed, and the first consumer, streak-processor, must derive
streaks." The full description also listed the routing file, the local dispatcher's retries and
dead-letter queue, the shared consumer module, streak reads, the app's streak display and the smoke
checks. It left out challenges, analytics, notifications, the reminder schedule and the AWS
deployment.

Slice 4 made every habit change and every logged day an event on the bus, but nothing reads those
events yet. This slice connects the bus to its consumers and adds the first one. Each logged day
now updates the member's **streak** for that habit, meaning the number of consecutive days they did
it, and the member sees their current and longest streak wherever their habit appears. The plumbing
built here is what challenges, analytics and notifications plug into in slices 6 to 8:
- routing,
- retries and the dead-letter queue,
- discarding repeated events,
- following one event from click to consumer.

The system design already fixes:
- The flow: Event Tracking stores the entry, publishes `ActivityLogged`, and the streak processor
  computes the streak asynchronously, never in the member's request (constitution Principle IV,
  section 4.4).
- Ownership: streaks are Event Tracking's data, computed by a consumer inside Event Tracking's
  boundary and stored in Event Tracking's own high-throughput store. Event Tracking serves the
  streak reads (sections 3 and 5).
- The events and their fields: `ActivityLogged` as slice 4 defined it, and `StreakUpdated` with
  user, team, habit, current streak and longest streak (section 4.3).
- Routing: rules match on source and event type only, are defined once and are shared by the local
  stand-in and the cloud deployment (section 4.3, D4).
- Delivery: consumers are retried and then dead-lettered, and each records the events it has
  processed so a repeat changes nothing (section 4.3, Principle IV).

This spec doesn't reopen any of them.

**Actors:**
- **Member:** any signed-in user, whatever their role, looking at their own habits.
- **Manager / Administrator:** named only to state what they must *not* see.
- **Operator:** whoever runs the platform and needs to see that events flow, find the ones that
  failed and follow one event through the system. Locally this is the evaluator or a developer.
- **Evaluator:** a grader who runs the submission locally and follows the walkthrough.

## Clarifications

### Session 2026-11-30

- Q: How does the streak read find out what "today" is for the member, so it can tell whether
  their current streak has lapsed? → A: The app sends its local date with each read. The service
  accepts it only within ±1 day of its own UTC date and applies the lapse rule itself.
- Q: What should happen when the streak processor saves the new streak but crashes or fails
  before it publishes `StreakUpdated`? → A: The outgoing `StreakUpdated` is saved with the streak
  change and the processed record, and marked sent once the bus accepts it. A redelivery finding it
  unsent publishes it again with the same event identifier; a redelivery finding it sent publishes
  nothing.
- Q: How much of a habit's day-status history does the streak processor keep? → A: Every day status
  for the habit's whole life, with no expiry, so the longest streak is always computed from the
  entries as they stand (simplest design that meets FR-013).
- Q: How does the app show the new streak after the member logs a day, given the streak is computed
  asynchronously? → A: The app keeps showing the previous value and re-reads that habit's streak
  about once a second, stopping when the value changes or after 10 seconds. The app never computes
  streaks itself.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - See my streak for each habit (Priority: P1)

A member marks "Drink 8 glasses of water" as done today, as they did yesterday and the day before.
The habit card on their dashboard now shows a current streak of 3 days and their longest streak so
far. The same numbers appear in their habit list and on the habit's own page. If they miss a day,
or leave a day unlogged, the current streak starts again from their next done day, while the longest
streak keeps their best run.

**Why this priority**: It is the visible result of this slice and the first time an asynchronous
consumer produces data a member sees. It proves the case study's flow from logging through the
event bus to derived data and back to the app.

**Independent Test**: For a habit whose two previous days are done (seeded on the bus, see
Assumptions), mark today as done and check that the dashboard, the habit list and the habit page
show a current streak of 3 and a longest streak of 3, and that a `StreakUpdated` event reached
the bus. Change today to missed and check that the current streak shows 0 and the longest shows 2.
On a brand-new habit, marking today and then yesterday as done shows the streak appear at 1 and
grow to 2.

**Acceptance Scenarios**:

1. **Given** a member's habit with done entries on consecutive days up to today or yesterday, **When**
   they view the habit, **Then** they see a current streak equal to the number of those days, and a
   longest streak at least that large.
2. **Given** a member who has just marked a day as done, **When** they stay on the dashboard or the
   habit page, **Then** the streak shown updates within a few seconds without reloading the page.
3. **Given** a habit whose latest done day is before yesterday on the member's own calendar, **When**
   the member views it, **Then** the current streak shows 0 and the longest streak is unchanged.
4. **Given** a habit with no done entries, **When** the member views it, **Then** both streaks show
   0, presented as "no streak yet" rather than an error or a blank.
5. **Given** another person's habit, **When** a member, a manager or an administrator asks for its
   streak through any route, including calling the service directly, **Then** nothing about it is
   returned, and the response doesn't confirm that the habit exists.
6. **Given** the streak can't be read for the moment, **When** the member opens the dashboard,
   **Then** their habits and today's controls still work, and the streak area says it is
   temporarily unavailable.

---

### User Story 2 - Corrections and late logging keep the streak right (Priority: P1)

A member forgot to log Saturday. On Monday they log Saturday as done, using slice 4's 7-day window,
and their streak joins up again. Later they notice they marked Thursday as done by mistake and
change it to missed. The streak breaks at Thursday, and the longest streak drops if that run was
their best. Whatever order the platform happens to process these changes in, and even if it
processes one of them twice, the member ends up with the same streak their entries describe.

**Why this priority**: Without it, streaks drift from the entries the member sees in their history,
and every later consumer (badges, challenge scores, analytics) inherits the error. The bus delivers
at least once and in no guaranteed order (slice 4, edge cases), so this isn't an optional
refinement.

**Independent Test**: Log a gap day late and check that the streak joins up. Change a done day
inside a run to missed and check that both streaks are recomputed. Then deliver the same set of
events again, in a shuffled order and with repeats, and check that the final streaks are identical
and no extra `StreakUpdated` was published. Days before the habit's creation are seeded on the bus
(see Assumptions).

**Acceptance Scenarios**:

1. **Given** a run broken by one unlogged day inside the logging window, **When** the member logs
   that day as done, **Then** the current and longest streaks count the joined-up run.
2. **Given** a done day inside a run, **When** the member changes it to missed, **Then** the run is
   split at that day, the current streak counts only the days after it, and the longest streak
   reflects the entries as they now stand, even if that makes it smaller.
3. **Given** a missed day changed to done and then back to missed, **When** all three changes have
   been processed, in any order, **Then** the streak is the one the final status describes.
4. **Given** an event that has already been processed and whose `StreakUpdated`, if any, the bus
   has accepted, **When** it is delivered again, **Then** nothing changes and no `StreakUpdated` is
   published.
7. **Given** the processor saved a streak change but failed before the bus accepted its
   `StreakUpdated`, **When** the event is delivered again, **Then** the streak is not changed again
   and the saved `StreakUpdated` is published with its original event identifier.
5. **Given** a change to a habit's entry that doesn't alter either streak, for example a missed day
   logged after an already-missed day, **When** it is processed, **Then** no `StreakUpdated` is
   published.
6. **Given** a change that alters the current or longest streak, **When** it is processed, **Then**
   exactly one `StreakUpdated` is published with the new values.

---

### User Story 3 - Events reach their consumers reliably (Priority: P1)

The operator relies on every published event reaching each consumer that subscribes to it. If a
consumer fails, the event is tried again a few times and, if it still fails, it is parked where the
operator can find it, instead of being lost or retried forever. One failing consumer doesn't stop
other events from being processed.

**Why this priority**: Slices 6 to 8 add three more consumers on the same pipeline. Routing, retries
and parking failed events have to be right once, here, so those slices only add rules and
consumers.

**Independent Test**: Publish an `ActivityLogged` and check that it reaches the streak processor
and that the resulting `StreakUpdated` is accepted by the bus. Then:
- make the streak processor fail on a valid event (for example with its store unavailable) and
  check that the event is retried with growing delays and then parked in the dead-letter queue
  with the reason;
- send an invalid event and check that it is parked at once, without retries;
- check that a valid event sent afterwards is still processed.

**Acceptance Scenarios**:

1. **Given** the routing rules, **When** an event is accepted by the bus, **Then** it is delivered
   to every consumer whose rule matches its source and type, and to no other.
2. **Given** an event no rule matches, **When** it is accepted, **Then** it is accepted and
   recorded as usual and delivered to no consumer. This is normal for events whose consumers
   arrive in later slices.
3. **Given** a consumer that fails on an event, **When** the failure is temporary, **Then** the
   event is retried with increasing delays and processed once the consumer succeeds.
4. **Given** a consumer that still fails after the last retry, **When** the retries run out,
   **Then** the event is placed in the dead-letter queue with its original content and the reason,
   and the operator can list what is there.
5. **Given** one event being retried, **When** other events arrive meanwhile, **Then** they are
   delivered and processed without waiting for it.
6. **Given** the stand-in bus restarts, **When** events were accepted before the restart, **Then**
   none that a consumer had already processed is processed again with a different result, and the
   routing rules are the same after the restart.

---

### User Story 4 - Follow one event through the pipeline (Priority: P2)

The operator investigating a member's report ("my streak didn't go up") follows that member's click
from the logging request through `ActivityLogged`, the streak processor and `StreakUpdated`, using
one correlation identifier in the logs and one trace, without seeing any wellness detail.

**Why this priority**: It makes the asynchronous half of the flow observable (Principle VII) and is
what the CloudWatch demo in slice 9 builds on. Streaks work without it, so it is P2.

**Independent Test**: Log a day, take the correlation identifier from the response, and find the
request, the `ActivityLogged` delivery, the streak processor's run and the `StreakUpdated` event
under that identifier in the logs and in one trace.

**Acceptance Scenarios**:

1. **Given** a logged day, **When** the streak processor handles its event and publishes
   `StreakUpdated`, **Then** both events and the processor's logs carry the correlation identifier
   of the original request, and the processor's work appears in the same trace.
2. **Given** an event that was dead-lettered, **When** the operator inspects it, **Then** they see
   its event identifier, type, correlation identifier and the failure reason.
3. **Given** the logs from the streak processor and the dispatcher, **When** they are searched,
   **Then** they contain opaque identifiers and counts only: no habit names, no session tokens.

---

### Edge Cases

- **What breaks a streak:** a missed day breaks it, and so does a day with no entry. Slice 4 left
  this to this slice.
- **When the current streak lapses:** the current streak counts consecutive done days ending on the
  member's latest done day. It is shown as current while that day is today or yesterday on the
  member's own calendar. After that it shows 0 until they log a done day again.
- **Today not logged yet:** before the member logs today, a run ending yesterday still counts as
  current, so the streak doesn't drop to 0 every morning. Logging today as missed ends it: the
  current streak shows 0.
- **Lapsing publishes nothing:** a streak that lapses because the member stopped logging changes
  what is *shown*, but no event happens and no `StreakUpdated` is published. Consumers learn about
  the change when the next entry is processed.
- **Late corrections and the longest streak:** corrections are possible only inside slice 4's 7-day
  window. A correction can lower the longest streak only when the best run lies inside that window.
  The longest streak always matches the entries as they currently stand.
- **Out-of-order changes to the same day:** when two changes to the same habit and day arrive in the
  wrong order, the one made later wins, judged by when the change happened, not when it arrived.
- **Repeated events:** an event delivered twice, or published twice by slice 4's outbox after a
  crash, has the same event identifier and changes nothing the second time.
- **Crash between saving and publishing:** if the processor saves a streak change but the bus never
  accepts its `StreakUpdated`, the event fails and is redelivered. The redelivery publishes the
  saved `StreakUpdated` with its original event identifier and changes nothing else. Downstream
  consumers that already saw it discard it as a repeat.
- **Logging that doesn't move the streak:** the app stops re-reading after 10 seconds and keeps
  showing the value it has, for example after a missed day following a missed day.
- **Completed and archived habits:** their entries can't change any more (slice 4), so their streaks
  stop updating. The longest streak stays visible. The current streak lapses like any other.
- **Habit created today:** a new habit has no streak until its first done day.
- **First event for a member:** a member whose first entry is a missed day gets a streak record with
  zero streaks. Reads before any entry show "no streak yet".
- **Malformed or unknown event:** an event that fails its schema check, or has an unsupported schema
  version, isn't retried pointlessly. It is dead-lettered with the reason at once.
- **Streak store unavailable:** the consumer fails, and the event is retried and dead-lettered
  if the outage outlasts the retries. Member requests to log days are unaffected, because they
  never wait for the consumer.
- **A teammate's shared habit:** teammates never see its streak. Slice 4's team view shows a shared
  habit's name, description, type and status only, and that doesn't change.

## Requirements *(mandatory)*

### Functional Requirements

**Routing and delivery** (system design section 4.3, D4)

- **FR-001**: The routing rules MUST be defined once, in the repository's event contracts, and be
  the only routing definition used by the local stand-in bus now and by the cloud deployment in
  slice 9. Each rule MUST match on event source and event type only and name its consumer.
- **FR-002**: This slice MUST add the rule that delivers `ActivityLogged` to the streak processor.
  Rules for consumers in later slices MUST NOT be added before those consumers exist.
- **FR-003**: Every event the bus accepts MUST be delivered to each consumer with a matching rule,
  independently. A failure or delay in one delivery MUST NOT block or slow the others, or other
  events.
- **FR-004**: A failed delivery MUST be retried a limited number of times with increasing delays.
  After the last failure the event MUST be placed in a dead-letter queue with its original content
  and the failure reason. Events that can never succeed (malformed, unknown schema version) MUST
  go to the dead-letter queue without retries.
- **FR-005**: The local stand-in bus MUST deliver events to consumers in the same shape the cloud
  bus does, so consumer code runs unchanged in both places (constitution Principle V). It MUST use
  the same local queue stand-in as the rest of the platform for its dead-letter queue.
- **FR-006**: The operator MUST be able to list what is in the dead-letter queue, with each event's
  identifier, type, correlation identifier and failure reason.
- **FR-007**: Events that a consumer publishes, such as `StreakUpdated`, MUST go through the same
  bus and the same routing as every other event.

**Shared consumer foundations** (Principles IV and VII)

- **FR-008**: Every consumer MUST check each incoming event against the platform envelope and its
  event schema before acting on it, and MUST reject an event that fails the check.
- **FR-009**: Every consumer MUST record each event identifier it has processed, in the same
  all-or-nothing step as the state change the event causes, and MUST treat an already recorded
  identifier as a no-op. The record MUST expire after a period comfortably longer than the bus's
  longest redelivery period. Any event the consumer must publish as a result MUST be saved in that
  same step and marked sent once the bus accepts it. A redelivered event whose saved event is still
  unsent MUST publish it again, with the same event identifier, and change nothing else.
- **FR-010**: Every event a consumer publishes MUST use the platform envelope and carry the
  correlation identifier and trace context of the event that caused it.
- **FR-011**: These foundations (envelope check, repeat detection, structured logging and
  publishing) MUST exist once and be shared by every consumer, including those in slices 6 to 8.

**Streaks**

- **FR-012**: A streak MUST be kept per member per habit, with two values: the current streak and
  the longest streak, both counted in days.
- **FR-013**: The streak rules MUST be:
  - A run is a sequence of consecutive calendar days whose entries are all done. A missed day or
    a day with no entry ends a run.
  - The current streak is the length of the run that ends on the habit's latest done day. It
    counts as current only while that day is the member's today or yesterday, and while no
    missed day is logged after it. Otherwise the current streak is 0.
  - The longest streak is the length of the longest run in the habit's entries as they currently
    stand.
- **FR-014**: The streak MUST be derived from the habit's entries as they stand after every
  processed change, so that the result is the same whatever order the changes arrive in and
  however often each is delivered. When two changes to the same habit and day disagree, the one
  that happened later MUST win.
- **FR-015**: The streak rules MUST be defined once, as a specification with shared example cases.
  Every implementation of the rules, in the consumer and in the read side, MUST be tested against
  those same cases (system design section 3.1).
- **FR-016**: Streaks MUST be computed by an asynchronous consumer of `ActivityLogged`, never in the
  member's request to log a day (Principle IV).
- **FR-017**: When a processed change alters a habit's current or longest streak, the consumer MUST
  publish exactly one `StreakUpdated` (one event identifier, published again only under FR-009's
  unsent rule) carrying the member, their team, the habit, the current streak and the longest
  streak. When nothing changed, it MUST publish nothing.
- **FR-018**: The streak consumer MUST belong to Event Tracking's boundary and use only Event
  Tracking's streak store (Principle II). It MUST NOT call other services.

**Streak reads** (Principle I)

- **FR-019**: A member MUST be able to read the current and longest streak of each of their own
  habits, one habit at a time and for all their habits at once.
- **FR-020**: Every streak read MUST carry the member's own calendar day, which the app takes from
  the device's local date. The service MUST accept that day only within one day either side of its
  own UTC date, the same tolerance as slice 4's logging window, and MUST reject any other day as
  invalid input. The service, not the app, MUST decide from that day whether the current streak is
  still current, and return 0 when it has lapsed.
- **FR-021**: Streaks MUST be readable only by the habit's owner, through every operation and for
  every role. A request for a habit the caller doesn't own MUST get the same response as for a
  habit with no streak data, and MUST NOT reveal whether the habit exists.
- **FR-022**: A streak read MUST answer from Event Tracking's own streak store, without calling the
  Habit service. If the store can't be reached, the read MUST return a "try again" response.

**Web app**

- **FR-023**: The app MUST show the current and longest streak on each habit card on the dashboard,
  in the habit list and on the habit's own page, with a clear "no streak yet" state.
- **FR-024**: After a member logs a day, the app MUST keep showing the habit's previous streak and
  re-read that habit's streak about once a second, without a page reload, until the value changes
  or 10 seconds have passed. The app MUST NOT compute streaks itself.
- **FR-025**: If streaks can't be loaded, the app MUST show the rest of the page normally and mark
  only the streak area as temporarily unavailable.
- **FR-026**: Any reusable streak display MUST live in the shared component library and use its
  design tokens.

**Contracts, privacy and operations**

- **FR-027**: The `StreakUpdated` event schema and the streak read operations MUST be committed to
  the repository's contracts before or alongside their implementation. Contract tests MUST check
  every published `StreakUpdated` and every streak read against them.
- **FR-028**: Authorization tests MUST prove that no member, manager or administrator can read
  another person's streak through any operation.
- **FR-029**: Logs, metrics, traces, dead-lettered events and error messages from this slice MUST
  identify people and habits only by opaque identifiers. They MUST NOT contain habit names,
  descriptions or session tokens.
- **FR-030**: The consumer, the dispatcher and the dead-letter queue MUST emit what the operator
  needs to see the pipeline's health: events delivered, deliveries failed and retried, and the
  number of events in the dead-letter queue (Principle VII).
- **FR-031**: The slice MUST run end to end on the local platform with one start command. Automated
  local checks MUST prove that a logged day produces a `StreakUpdated` and a matching streak read,
  that a failing event ends up in the dead-letter queue, and that no habit name or session token
  reaches the logs. The README MUST describe streaks and how to inspect the dead-letter queue.

### Key Entities

- **Streak:** one member's streak for one habit: the member, their team, the habit, the current
  streak, the longest streak, the latest done day, and when it was last recomputed. It belongs to
  Event Tracking and is written only by the streak consumer.
- **Day status (consumer's copy):** the consumer's own record of each day's status for a habit, with
  the time of the change that set it (the event's `occurredAt`). It lets the consumer recompute the
  streak whatever order changes arrive in. It is derived from `ActivityLogged` events, kept for the
  habit's whole life with no expiry, and belongs to Event Tracking.
- **Processed-event record:** an event identifier a consumer has already processed, with an
  expiry, and the event it must publish as a result, if any, with whether the bus has accepted
  it. Each consumer keeps its own.
- **Routing rule:** a source and event type, and the consumer that receives matching events.
- **Dead-lettered event:** an event that couldn't be processed, kept with its original content,
  the consumer it was meant for, and the failure reason.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After a member marks a day as done, the updated streak is visible in the app within 5
  seconds in 95% of cases on the local platform, without reloading the page, with up to 10 members
  logging at once.
- **SC-002**: In the automated tests, for every shared example case and for at least 100 shuffled
  orderings with repeated events, the final streaks equal those computed directly from the final
  entries. That holds in 100% of runs.
- **SC-003**: Delivering every event of a test run a second time changes zero streaks and publishes
  zero additional `StreakUpdated` events.
- **SC-004**: With 10 members logging at once on the local platform, every resulting `StreakUpdated`
  reaches the bus within 10 seconds of its `ActivityLogged`. On AWS (slice 9) the same holds with 50
  members at once. The local figure is lower because DynamoDB Local serves only about 8–16 writes a
  second (research R17).
- **SC-005**: An event the consumer can't process is in the dead-letter queue, with its reason,
  within 2 minutes on the local platform, and events sent after it are processed normally during
  that time.
- **SC-006**: 100% of attempts in the automated authorization tests to read another person's
  streak are refused, for every role.
- **SC-007**: A search of every event, dead-lettered event and log entry produced by the full test
  suite and a walkthrough run finds zero habit names, descriptions or session tokens.
- **SC-008**: An evaluator following the README on a fresh local installation, in under 5 minutes:
  - sees a streak appear after marking today as done;
  - sees it grow to 2 after logging yesterday with the README's API command (the app offers only
    days from the habit's creation date);
  - can list the dead-letter queue.

## Assumptions

- **Streaks are in days:** habits are daily (slice 4), so a streak counts consecutive calendar days.
  There are no weekly streaks, rest days or "streak freezes".
- **Unlogged days break a streak:** this is what members expect from streak features in other apps,
  and slice 4 deliberately left the choice to this slice. The 7-day logging window lets members
  repair a forgotten day.
- **Yesterday still counts:** a run ending yesterday is still current, so a member who hasn't
  logged today yet doesn't see their streak reset first thing in the morning.
- **Lapses are computed on read:** whether a run is still current depends on today's date, so the
  read side decides it (FR-020). No scheduled job rewrites lapsed streaks, and no event announces a
  lapse. Slices 6 to 8 react to `StreakUpdated` for growth and resets that come from new entries,
  which is what badges and challenge progress need.
- **The consumer keeps its own copy of day statuses:** it can't read Event Tracking's relational
  store (the streak consumer is outside the request path, and the system design gives it only the
  streak store). It rebuilds the habit's runs from the `ActivityLogged` events it has processed.
  Each event carries the day and the status in `data`, and the time of the change in the
  envelope's `occurredAt`. It keeps every day status, which is at most one small record per habit
  per day.
- **Streaks start with this slice:** entries logged before this slice was deployed were published to
  a bus with no consumers, so they aren't replayed. Locally, a fresh installation has no earlier
  entries. In AWS, slice 9 deploys this slice before any real use. No backfill tool is needed.
- **Retry policy values:** locally, a few retries with delays of seconds keep the smoke checks fast.
  In AWS, slice 9 sets the cloud bus's retry policy and maximum event age. The repeat records
  outlive both.
- **Past days in checks and demos are seeded on the bus:** slice 4's logging window accepts no day
  before the day before a habit was created, and the app offers none before its creation date. On
  a fresh installation, a streak longer than 2 can't be built through Tracking's API. The
  automated checks therefore publish valid `ActivityLogged` events for earlier days of the
  member's own habit straight to the local bus. They are exactly what Tracking would publish, so
  routing, the streak processor and the reads are exercised unchanged. At least one day per
  check still goes through Tracking's API, so the full path from the member's request is
  covered.
- **Dead-lettered events are inspected, not replayed:** the operator can list them. Sending them
  again uses the queue's standard tooling and isn't built here.
- **Teammates and managers see no streaks:** team-level streak figures, if any, come from the
  Insight service's aggregates in slice 7, with its minimum group size.
- **Only the streak processor consumes events in this slice:** `HabitCreated`, `HabitCompleted` and
  `HabitArchived` stay unrouted until slices 6 and 8 add their consumers. `StreakUpdated` is
  published and recorded but not yet consumed.
- **Dependencies:** this slice relies on slice 2's local bus stand-in, local high-throughput store,
  local queue stand-in, telemetry stack, app shell and component library, slice 3's sessions, and
  slice 4's events, outbox, logging window and habit pages.
