# Feature Specification: Notifications and Reminders

**Feature Branch**: `007-notifications-reminders`

**Created**: 2026-12-04

**Status**: Draft

**Input**: User description: "Slice 8 from section 11 of docs/architecture/system-design.md:
Notifications and reminders. Build the Notification worker (event handlers, no domain layer per D16,
no public API). EventBridge routes HabitCreated, HabitArchived, HabitCompleted, ActivityLogged,
StreakUpdated, ChallengeJoined, ChallengeProgressUpdated, BadgeAwarded and ReminderDue to an SQS
notification queue with its own dead-letter queue, and the worker consumes it. It keeps a reminder
projection in the notification-reminders DynamoDB table from HabitCreated and HabitArchived, and a
daily scheduled ReminderDue rule triggers reminders for habits not yet logged that day. Every
notification (reminder, challenge update, streak or badge milestone) is delivered as a structured log
entry (D7): a dedicated log group in AWS, a Loki label locally, keyed by opaque user ID with
categorical content only, readable by operators only. ChallengeProgressUpdated applies the minimum
group size of 3 before showing anything. Consumption must be idempotent under redelivery. Locally the
event dispatcher needs an SQS target type (ElasticMQ) and a scheduled-rule stand-in for ReminderDue;
add the queues, the table, the reminder-due event schema in contracts/events, and notifications plus
notifications-load smoke checks that read the entries from Loki. Slice 7 (insights) is being built in
parallel on another branch and only adds Lambda routing rules, so keep the dispatcher changes
self-contained."

Slices 4 to 6 record what members do and turn it into streaks, challenge standings and badges. None
of it reaches the member unless they open the app. The case study's step 6 closes that loop: "the
Notification Service sends reminders and milestones". This slice adds it:
- Every evening, a member who hasn't yet logged one of their active habits that day gets **one
  reminder**.
- A member is told when a habit's streak reaches a **milestone**, when they earn a **badge**, when
  they **join a challenge**, and when their **team** reaches a milestone in a challenge.

The system design already fixes:
- **Delivery:** a notification is a structured log entry, not an email or an in-app message (D7). In
  AWS the entries go to a dedicated log group, locally they carry their own Loki label. Only operators
  can read them (section 5).
- **Content:** entries are keyed by the member's opaque identifier and hold categorical content only:
  kinds, identifiers, activity types, dates and counts, never a habit name, a challenge name or any
  other free text (constitution Principle I, the one exception for logs).
- **Shape of the service:** Notification is a worker made of event handlers, with no domain layer
  (D16) and no public operations (section 3). It reads only its own high-throughput store,
  `notification-reminders` (section 3, task role in section 9.2).
- **Input:** the events it receives and their fields (section 4.3): `HabitCreated`, `HabitArchived`,
  `HabitCompleted`, `ActivityLogged`, `StreakUpdated`, `ChallengeJoined`, `ChallengeProgressUpdated`,
  `BadgeAwarded`, and `ReminderDue` from a daily scheduled rule. All of them reach the worker through
  its own queue, which has its own dead-letter queue.
- **The minimum group size:** 3, for anything that shows a team figure (section 13, Q7).
- **Local stand-ins:** the event dispatcher forwards to the queue stand-in and emits `ReminderDue` on
  the schedule (section 9.1).

This spec doesn't reopen any of them.

**Actors:**
- **Member:** any signed-in user, whatever their role, as the person a notification is for. A member
  never reads notification entries themselves in this slice: an operator, or a later delivery channel,
  does.
- **Operator:** whoever runs the platform. Reads the notification entries, follows an event through
  the pipeline, and deals with what lands in the dead-letter queue.
- **Manager and administrator:** named only to state what they must *not* get: any access to
  notification entries through the product.
- **Evaluator:** a grader who runs the submission locally and follows the walkthrough.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Daily reminder for habits not yet logged (Priority: P1)

A member has two active habits, "Morning run" (exercise) and "8 glasses" (hydration). By the evening
they have marked the run as done but logged nothing for hydration. At the daily reminder time, the
platform delivers one reminder for them, saying that one habit of type hydration is still open today.
The next day they log both habits before the evening, and get no reminder. After they archive the
hydration habit, it is never in a reminder again.

**Why this priority**: Reminders are the first thing the case study names for this service ("reminders,
challenge updates, milestone messages"), and the only notification that doesn't depend on the
challenge slice. It also needs the worker's whole path: the queue, its own copy of members' habits,
the schedule and the delivery channel.

**Independent Test**: For fresh members, create habits, log some of them for a day and leave others
open, archive one and complete another, then trigger the reminder run for that day on the local
platform. Check in the notification log entries that each member with an open habit got exactly one
reminder listing exactly their open habits, and that members with nothing open got none. Trigger the
run for the same day again and deliver every habit event a second time, and check that no extra
reminder appears.

**Acceptance Scenarios**:

1. **Given** a member with at least one active habit that has no entry, done or missed, for the
   reminder day, **When** the daily reminder run for that day is processed, **Then** exactly one
   reminder is delivered for that member, identifying each open habit by identifier and activity type.
2. **Given** a member all of whose active habits have an entry for the reminder day, **When** the run
   is processed, **Then** no reminder is delivered for them.
3. **Given** a habit that has been archived or marked as completed, **When** any later run is
   processed, **Then** that habit is not counted as open and doesn't cause a reminder.
4. **Given** a run for a day that has already been processed, **When** it is delivered or triggered
   again, **Then** no member gets a second reminder for that day.
5. **Given** a habit whose day was logged before the worker learned the habit exists (its events
   arrived out of order), **When** the run for that day is processed, **Then** the habit isn't counted
   as open.
6. **Given** a habit that was archived or completed before the worker learned it was created, **When**
   the creation event arrives afterwards, **Then** the habit stays inactive and never causes a
   reminder.

---

### User Story 2 - Personal milestone messages: streaks and badges (Priority: P1)

A member logs a seventh done day in a row on their exercise habit. Within a few seconds, the platform
delivers a message for them saying that habit's streak reached 7 days, and, because it is their first
7-day streak, a second message saying they earned the "One week strong" badge. A correction later
drops the streak to 5 and back to 7: no second 7-day message is delivered.

**Why this priority**: Milestones are the second half of the case study's step 6, and they reuse the
streaks and badges slices 5 and 6 already publish. They are the notifications an evaluator sees first
in the walkthrough, because the very first done day earns "First step".

**Independent Test**: For a fresh member, log a first done day, then seed the two days before it as
done on the bus so the habit's streak reaches 3. Check that the notification entries hold one "First
step" badge message, one streak message for the 3-day milestone, and nothing else for that member. Deliver every event again, in a shuffled order,
and check that no message is repeated.

**Acceptance Scenarios**:

1. **Given** a habit whose current streak reaches or passes a milestone (3, 7, 14, 30, 60 or 100
   days), **When** that streak change is processed, **Then** one streak milestone message is delivered
   for the habit's owner, carrying the habit's identifier, its activity type and the milestone.
2. **Given** a streak change that jumps past several milestones at once, for example from 2 to 9 days
   after a late-logged day joins two runs, **When** it is processed, **Then** one message is delivered,
   for the highest milestone reached, and the milestones it skipped are never announced later.
3. **Given** a habit whose milestone was already announced, **When** a later change reaches the same
   milestone again, whether through a redelivery, a correction or a rebuilt streak, **Then** nothing is
   delivered.
4. **Given** a badge awarded to a member, **When** the award is processed, **Then** one badge message
   is delivered for that member, carrying the badge's identifier. An award delivered again produces
   nothing.

---

### User Story 3 - Challenge updates for participants (Priority: P2)

A member joins "January Move" and gets a message confirming it, with the challenge's activity type,
dates and target. Their team has four participants. When the team's percent complete passes 25%, then
50%, every participant of that team gets one message per milestone. A colleague on a two-person team
gets the join confirmation, but no team messages until a third teammate joins.

**Why this priority**: "Challenge updates" are named in the case study, but they depend on slice 6 and
the rest of the slice works without them. They are also where privacy is most at risk: a team figure
sent about a team of one or two could reveal what one person did.

**Independent Test**: With one team of three or more participants and one team of two, joined through
the Challenge service, mark days as done until the larger team passes a milestone. Check that each
member got one join confirmation, that every participant of the larger team got exactly one message
for that milestone, and that nobody on the smaller team got any team message. Deliver the events again
and check that nothing is repeated.

**Acceptance Scenarios**:

1. **Given** a member who joins a challenge, **When** the join is processed, **Then** one join
   confirmation is delivered for them, carrying the challenge's identifier, activity type, start and
   end dates and target, and no challenge name or description.
2. **Given** a team standing update whose team has 3 or more participants and whose percent complete
   has reached or passed a milestone (25%, 50%, 75% or 100%) not yet announced for that team in that
   challenge, **When** it is processed, **Then** one message is delivered for each participant of that
   team known to the worker, carrying the challenge's identifier, the milestone, the team's percent
   complete and its number of participants.
3. **Given** a team standing update whose team has fewer than 3 participants, **When** it is processed,
   **Then** nothing about that team is delivered to anyone, and no milestone counts as announced.
4. **Given** an update that passes several milestones at once, or a team that passes milestones while
   it has fewer than 3 participants and later reaches 3, **When** the first update with 3 or more
   participants is processed, **Then** only the highest milestone reached is announced, and the lower
   ones are never announced later.
5. **Given** a milestone already announced for a team, **When** the team's percent complete drops below
   it and rises again, or the update is delivered again, **Then** nothing is delivered.
6. **Given** a team standing update, **When** it is delivered, **Then** no message names or counts any
   individual's progress, and no message goes to anyone who isn't a participant of that team in that
   challenge.

---

### User Story 4 - Operator reads, follows and recovers notifications (Priority: P2)

An operator opens the platform's log viewer and filters the notification entries for one member's
opaque identifier: they see that member's reminders and milestones, newest first, with their kinds and
categorical details. They follow one badge message back, by its correlation identifier, to the
member's request that logged the day. Later, a malformed message lands on the notification queue; it
is set aside in the notification dead-letter queue at once, with a reason, and the messages behind it
keep flowing.

**Why this priority**: Notifications delivered as log entries are only useful if operators can find
them, and an asynchronous worker is only trustworthy if failures are visible. The rest of the slice
can be demonstrated without the recovery path, so it comes after the notifications themselves.

**Independent Test**: Produce a reminder and a milestone for a fresh member and find both in the log
viewer by the notification label and the member's identifier, with the correlation identifier of the
triggering request. Check that none of them appears in a search of the services' ordinary logs as a
notification. Put a malformed message on the queue and check that it reaches the dead-letter queue
within a minute without retries, while a valid event sent after it is still delivered.

**Acceptance Scenarios**:

1. **Given** any delivered notification, **When** an operator queries the notification entries, **Then**
   it appears under the dedicated notification label (locally) or log group (in the cloud), with the
   member's opaque identifier, the notification kind, its categorical details, the date it is about,
   and the correlation identifier and trace context of the event that caused it.
2. **Given** a member, manager or administrator using the product, **When** they look for notification
   entries through any route, **Then** there is none: the service offers no operation that returns
   them.
3. **Given** a message that can never be processed (it fails the envelope or schema checks, has an
   unsupported schema version or an unknown event name), **When** the worker receives it, **Then** it
   is moved to the notification dead-letter queue at once, without retries, with a reason naming the
   check that failed, and other messages are unaffected.
4. **Given** a message that fails for a temporary reason (the worker's store can't be reached), **When**
   the failure lasts, **Then** the message is retried a bounded number of times and then moved to the
   dead-letter queue, and the worker keeps processing other messages.
5. **Given** the local platform, **When** an operator or a local check wants to see a reminder run
   without waiting for the evening, **Then** they can trigger the run for a chosen day.

---

### Edge Cases

- **Redelivery:** the queue delivers at least once, and the processors may republish an event with the
  same identifier. Every notification has a natural identity (one reminder per member per day, one
  message per member per badge, per habit per streak milestone, per member per challenge joined, per
  member per team milestone), so a redelivered or republished event, or a run triggered twice, never
  delivers a second copy.
- **Crash between delivering and recording:** if the worker stops after writing an entry but before
  recording that it did, the message comes back and the entry may be written twice. Notifications are
  never lost to that crash. This is the one accepted way a duplicate can appear.
- **Events out of order:** the queue doesn't keep order. A logged day can arrive before its habit's
  creation, an archive before the creation, and a team update before the join that caused it. Each
  case must end as if the events had arrived in order, except that a participant whose join hasn't been
  processed yet misses a team milestone announced in between.
- **Missed and done count the same for reminders:** a day marked missed has been logged. Only a day with
  no entry at all is open.
- **A day changed back and forth:** once a habit has any entry for a day, it is logged for that day,
  whatever later corrections say.
- **Logging after the reminder:** a member who logs after the run has already reminded them gets
  nothing more for that day.
- **Habit created after the run:** a habit created after that day's run doesn't cause a reminder for
  that day.
- **Team-shared habits:** reminders and streak messages go to the habit's owner only, never to the
  teammates who can see the habit.
- **Members with no active habits:** get no reminder.
- **Deactivated members:** the Identity service publishes no events, so the worker can't tell that a
  member was deactivated. Their active habits keep causing reminders, which only operators see. Accepted
  for this slice.
- **Habits from before this slice:** habits created before the worker started receiving `HabitCreated`
  aren't in its copy, so they cause no reminders until a later slice replays them. A fresh installation
  has none.
- **Run processed late:** if the worker was down when the run was due, it processes the run when it
  comes back, still for the day the run was for, and the reminders say which day they are about. A
  run more than 7 days old delivers nothing: by then the worker no longer keeps the logged days it
  would need (plan research R6).
- **Many habits in one run:** a run covers every member with an open habit. If it fails half-way, it is
  retried, and members already reminded aren't reminded again.
- **Streak milestones after a break:** a habit's milestone is announced once. A member who breaks a
  7-day streak and builds another one isn't told about 7 days again (see Assumptions).
- **Team below the minimum group size:** no team figure is ever delivered while the team has fewer
  than 3 participants, not even to its own members.
- **Badge for a member the worker knows nothing else about:** still delivered; badge messages need no
  other data.
- **Queue stand-in unreachable (local):** the dispatcher retries forwarding as it does for function
  deliveries, then records the failure in its own logs. The event is lost locally; this is a
  local-only limitation, as for the dispatcher's pending retries.
- **Worker restarts:** messages not yet acknowledged return to the queue and are processed again, with
  no duplicates (see redelivery).

## Requirements *(mandatory)*

### Functional Requirements

**Routing and the queue** (system design sections 4.3 and 9.1)

- **FR-001**: The single routing definition from slice 5 MUST add delivery of `HabitCreated`,
  `HabitArchived`, `HabitCompleted`, `ActivityLogged`, `StreakUpdated`, `ChallengeJoined`,
  `ChallengeProgressUpdated` and `BadgeAwarded` to the Notification service's queue. Every existing
  delivery to the streak and challenge consumers MUST stay unchanged.
- **FR-002**: A schedule MUST publish one `ReminderDue` event a day, carrying the day the reminders are
  for, and it MUST reach the same queue. The daily time MUST be configuration, not code.
- **FR-003**: The queue MUST have its own dead-letter queue. A message the worker fails to process a
  bounded number of times MUST move there; the bound is decided in the plan.
- **FR-004**: The `ReminderDue` event schema MUST be committed to the repository's event contracts
  before or alongside its implementation, and the system design's event catalog MUST say who publishes
  it.
- **FR-005**: The queue MUST receive the same message for an event locally and in the cloud, so the
  worker has no local branch (constitution Principle V).

**The worker** (D16, D7)

- **FR-006**: The Notification service MUST consume its queue continuously, with one handler per event
  name, and MUST offer no public operations. It keeps its health check.
- **FR-007**: The worker MUST check every message's envelope and its `data` against the event's schema
  and supported schema version. A message that fails, or whose event name it doesn't handle, MUST go to
  the dead-letter queue at once without retries, with a reason naming the check that failed.
- **FR-008**: The worker MUST read and write only its own high-throughput store. It MUST NOT call any
  service or read another service's store (Principle II).
- **FR-009**: Each notification MUST have an identity, and the worker MUST deliver each identity at
  most once, however often the events that cause it are delivered and in whatever order (Principle IV).
  The only exception is a crash between writing an entry and recording it, which may repeat that entry
  and MUST NOT lose it. The identities are:
  - a reminder: the member and the day;
  - a streak milestone: the habit and the milestone;
  - a badge message: the member and the badge;
  - a join confirmation: the member and the challenge;
  - a team milestone: the member, the challenge and the milestone.
- **FR-010**: A temporary failure, such as the store being unreachable, MUST leave the message on the
  queue to be retried, and MUST NOT stop the worker from processing other messages.

**Reminders**

- **FR-011**: The worker MUST keep its own record of every member's habits from `HabitCreated`: the
  habit, its owner, its activity type and whether it is active. `HabitArchived` and `HabitCompleted`
  MUST mark it inactive for good, whichever order the events arrive in.
- **FR-012**: The worker MUST record, from `ActivityLogged`, each day on which a habit has an entry,
  done or missed, for at least as long as that day can still be the subject of a reminder run. It MUST
  record the day even when it doesn't know the habit yet.
- **FR-013**: When a `ReminderDue` for a day is processed, the worker MUST deliver one reminder for each
  member who has at least one active habit with no entry for that day, created on or before that day.
  A habit's creation day is the day its `HabitCreated` occurred. The reminder MUST list each such
  habit by identifier and activity type and say which day it is about.
  Members with no open habit MUST get nothing.

**Milestones**

- **FR-014**: When a `StreakUpdated` shows a habit's current streak at or above a milestone (3, 7, 14,
  30, 60 or 100 days) that hasn't been announced for that habit, the worker MUST deliver one streak
  milestone message for the highest such milestone, and MUST count every lower milestone as announced.
  The message carries the habit's identifier, its activity type when known, and the milestone.
- **FR-015**: When a `BadgeAwarded` is processed, the worker MUST deliver one badge message for the
  member, carrying the badge's identifier. Badge names and descriptions MUST NOT appear in the entry.
- **FR-016**: `HabitCompleted` and `ActivityLogged` MUST NOT produce messages of their own: badges
  already celebrate the milestones they lead to.

**Challenge updates** (Principle I, system design section 5)

- **FR-017**: When a `ChallengeJoined` is processed, the worker MUST deliver one join confirmation for
  the member, carrying the challenge's identifier, activity type, start and end dates and target, and
  MUST record the member as a participant of their team in that challenge.
- **FR-018**: When a `ChallengeProgressUpdated` is processed and the event's number of participants is
  at least 3, and the team's percent complete is at or above a milestone (25%, 50%, 75% or 100%) not yet
  announced for that team in that challenge, the worker MUST deliver one team milestone message to each
  participant of that team it has recorded, for the highest such milestone, and MUST count every lower
  milestone as announced. The message carries the challenge's identifier, the milestone, the team's
  percent complete and its number of participants.
- **FR-019**: When the event's number of participants is below 3, the worker MUST deliver nothing about
  that team and MUST NOT count any milestone as announced. The suppression MUST be applied by the
  worker before anything is written, never left to whoever reads the entries.
- **FR-020**: A message MUST NOT carry any individual's identity, progress or badges other than its
  recipient's own, and team messages MUST go only to that team's participants in that challenge.

**Delivery as log entries** (D7, Principle I)

- **FR-021**: Every notification MUST be delivered as one structured log entry, separate from the
  service's operational logs: written to a dedicated log group in the cloud, and carrying a dedicated
  label locally, so it can be found, and access to it restricted, on its own.
- **FR-022**: An entry MUST contain only: the member's opaque identifier, the notification kind, the
  notification's identity, categorical details (identifiers, activity types, dates, counts, milestones),
  the time it was delivered, and the correlation identifier and trace context of the event that caused
  it. It MUST NOT contain a habit name, a challenge name or description, a badge's display text, an
  email address, a session token or any other free text.
- **FR-023**: Notification entries MUST be readable only by operators: no service, app page or role
  in the product can read them, and in the cloud only the operators' access covers the dedicated log
  group.
- **FR-024**: The worker's operational logs, traces and dead-lettered messages MUST identify people,
  habits and challenges only by opaque identifiers, and MUST NOT repeat a notification's content.

**Local platform** (Principle V)

- **FR-025**: The local event dispatcher MUST forward events to queue targets in the local queue
  stand-in, in the shape the cloud queue receives (FR-005), and MUST publish `ReminderDue` on a
  configurable daily schedule. It MUST let an operator or a check trigger a run for a chosen day.
- **FR-026**: The dispatcher changes MUST be self-contained: queue delivery and the schedule are added
  beside the existing function delivery, without changing how function targets are configured or
  delivered, so that slice 7, built in parallel, which only adds function routing rules, merges
  without conflicts beyond the routing definition itself.
- **FR-027**: The local platform MUST create the notification queue, its dead-letter queue and the
  worker's store at startup, as it does for the existing queues and tables. The dispatcher's local
  dead-letter listing MUST also cover the notification dead-letter queue.
- **FR-028**: The local log pipeline MUST give notification entries their own label in the log store,
  so they can be queried apart from operational logs.

**Contracts, checks and documentation**

- **FR-029**: Contract tests MUST check the worker against every event schema it consumes and the
  `ReminderDue` schema, and MUST check that every routing rule names an existing target.
- **FR-030**: Automated tests MUST cover every handler, the notification identities under shuffled,
  repeated delivery, the minimum group size for team messages, and the content rules for entries.
- **FR-031**: A `notifications` local check MUST prove, reading the entries from the local log store,
  that a reminder run delivers one reminder per member with an open habit and none otherwise, that a
  first done day produces a "First step" badge message, that a streak milestone and a join confirmation
  are delivered, that a team below 3 participants gets no team message, that redelivered events and a
  repeated run deliver nothing new, and that no entry contains a habit name, a challenge name or a
  session token.
- **FR-032**: A `notifications-load` local check, run only when named, MUST measure the delivery times
  in the success criteria below.
- **FR-033**: The README MUST describe notifications and reminders, how an operator reads them locally,
  and how to trigger a reminder run; the walkthrough MUST show the reminder and milestone entries.

### Key Entities

- **Notification:** one message for one member: its kind (reminder, streak milestone, badge, challenge
  joined, team milestone), its identity, its categorical details, the day it is about and when it was
  delivered. Exists only as a log entry; the worker keeps no copy of its content.
- **Habit record (worker's copy):** a habit's identifier, owner, activity type, the day it was created
  and whether it is still active, built from `HabitCreated`, `HabitArchived` and `HabitCompleted`. Used
  only to decide reminders.
- **Logged day (worker's copy):** that a habit has an entry for a day, from `ActivityLogged`. Kept only
  as long as a reminder run can still ask about that day, so the worker never holds a history of
  anyone's days.
- **Challenge participant (worker's copy):** that a member takes part in a challenge as a member of a
  team, from `ChallengeJoined`. Used only to address team milestone messages.
- **Delivery record:** that a notification identity has been delivered, and, for milestones, which ones
  count as announced. It is what makes redelivery harmless. The plan's data model splits it in two:
  a delivery claim per exact notification, and a milestone record per habit or per team in a
  challenge.
- **Reminder run:** one day's `ReminderDue`, published by the schedule or triggered locally.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A badge, streak or join message caused by a member's action is delivered within 10
  seconds of the action in 95% of cases on the local platform, with 10 members acting at once.
- **SC-002**: A reminder run covering 100 active habits of 50 members delivers every due reminder within
  60 seconds of the run being triggered on the local platform.
- **SC-003**: Delivering every event of a test run a second time, in a shuffled order, and triggering
  the same reminder run twice, delivers zero additional notifications.
- **SC-004**: Across the automated tests and a walkthrough run, zero team messages are delivered for a
  team with fewer than 3 participants, and zero reminders name a habit that was logged that day,
  archived or completed.
- **SC-005**: A search of every notification entry, operational log entry and dead-lettered message
  produced by the full test suite and a walkthrough run finds zero habit names, challenge names or
  descriptions, badge display texts, email addresses or session tokens.
- **SC-006**: A message that can never be processed reaches the dead-letter queue within 1 minute, and
  valid messages behind it are still delivered within the times in SC-001.
- **SC-007**: An evaluator following the README on a fresh local installation, in under 10 minutes,
  logs a first done day and triggers a reminder run, then finds the "First step" badge message and
  their reminder in the log viewer.

## Assumptions

- **One reminder time for everyone:** the platform has one daily reminder time, in UTC and set by
  configuration (an evening hour for the platform's users, for example 17:00 UTC), and a run is about
  that UTC day. Members' own time zones and their own reminder times are left out; slice 4 already
  judges "today" on the member's calendar with a one-day tolerance, and an evening UTC run falls on the
  same calendar day for most of the platform's users.
- **One reminder per member per day, not per habit:** it lists every open habit, so a member with five
  habits gets one message, not five.
- **No opting out:** members can't turn reminders or milestone messages off in this slice. There is no
  public operation to do it, and entries are only seen by operators.
- **Milestone values:** streak milestones are 3, 7, 14, 30, 60 and 100 days, and team milestones are
  25%, 50%, 75% and 100% of a challenge. They are fixed in this slice and documented with the worker.
- **Milestones are announced once:** each streak milestone once per habit, and each team milestone once
  per team per challenge, so corrections, which can lower and raise a figure, and events arriving out of
  order never repeat a message. A rebuilt streak isn't announced again; a member who wants that is
  better served by the badge rules, which already reward the longest streak.
- **Team milestones rather than every change:** a team standing changes with every counted day, so a
  message per change would flood every participant and, with events out of order, could even report an
  older figure after a newer one. Announcing only the highest milestone reached avoids both.
- **Join confirmations need no group size:** a join confirmation tells a member about their own action
  and carries no team figure.
- **Who gets team messages:** the participants the worker has recorded from `ChallengeJoined`. A member
  whose join is processed after a team update misses that one announcement.
- **What a notification looks like to a member:** wording, languages and presentation belong to a
  future delivery channel. This slice records kinds and categorical details only, which is all the
  constitution allows in a log entry.
- **No in-app inbox, email or push:** D7 rejected them for the assignment. Nothing in the app changes in
  this slice.
- **Data starts with this slice:** habits, streaks, badges and joins from before the worker started
  receiving events aren't replayed. A fresh local installation has none.
- **Deactivated members still get reminders,** because the worker learns nothing about deactivation;
  see Edge Cases.
- **Past days in checks and demos are seeded on the bus,** as in slices 5 and 6, and a reminder run is
  triggered on demand rather than awaited.
- **Parallel slice 7:** the insights slice only adds function routing rules and its own function. Both
  slices add rules to the same routing definition, which is the one expected merge point.
- **Dependencies:** this slice relies on slice 2's worker skeleton, local platform and log pipeline,
  slice 4's habits, entries and outbox, slice 5's routing, dispatcher, dead-letter conventions and
  `StreakUpdated`, and slice 6's `ChallengeJoined`, `ChallengeProgressUpdated` and `BadgeAwarded`.
