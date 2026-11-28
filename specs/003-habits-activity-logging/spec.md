# Feature Specification: Habits and Activity Logging

**Feature Branch**: `003-habits-activity-logging`

**Created**: 2026-11-28

**Status**: Draft

**Input**: User description: "Habits and activity logging (slice 4 in section 11 of
docs/architecture/system-design.md): Habit plus Event Tracking, with the sync call and outbox."

This slice adds TeamPulse's first wellness data. People create habits, which are their wellness
goals, keep each one private or share it with their team, and log each day's task as done or
missed. When a goal has been achieved for good, they mark the whole habit as completed. Every
change that other parts of the platform care about is announced as an event. Nothing consumes
those events yet: streaks, challenge progress, analytics and notifications arrive in slices 5 to 8.
This slice guarantees that the events are recorded together with the change and always reach the
event bus.

The system design already fixes:
- The words used here: the walkthrough's "Activity" is a habit, `done` and `missed` apply to one
  day's task, and `completed` applies to the whole habit (section 2, Q4).
- Who owns what: habits belong to the Habit service, activity entries to the Event Tracking
  service (section 3).
- The one synchronous call between services: Event Tracking asks Habit about the habit
  (section 4.2).
- The events and their fields: `HabitCreated`, `HabitArchived`, `HabitCompleted` and
  `ActivityLogged` (section 4.3).
- The rule that events are stored with the change and published afterwards (D10).

This spec doesn't reopen any of them.

**Actors:**
- **Member:** any signed-in user, whatever their role. Employees, managers and administrators all
  keep their own habits, and their personal data stays private to them (system design section 2).
- **Teammate:** a member of the same team as a habit's owner.
- **Manager / Administrator:** the same people as members when they manage their own habits.
  This spec names them separately only to state what they must *not* see.
- **Evaluator:** a grader who runs the submission locally and follows the walkthrough
  ("register → create Activity → mark it missed / done / completed").

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Create and manage my habits (Priority: P1)

A member opens the habits area and creates a habit, for example "Drink 8 glasses of water". They
give it a name, an optional description and an activity type such as hydration, and choose whether
it stays private or is shared with their team. They see all their habits in one list, can search
it by name and filter it by activity type and status, and can rename a habit, change its
description or change who can see it. A habit they no longer want can be archived. Archiving
removes it from the default list but keeps its history.

**Why this priority**: Nothing else in this slice, or in slices 5 to 8, works without habits. It
is the walkthrough's "create Activity" step.

**Independent Test**: Sign in, create one private and one team-shared habit, and check that both
appear in the list with the right activity type and visibility. Edit one, archive the other, and
check that the filters and the name search find the right habits.

**Acceptance Scenarios**:

1. **Given** a signed-in member, **When** they create a habit with a valid name, an activity type
   from the supported list and a visibility, **Then** the habit is saved as active and owned by
   them, and appears at the top of their habit list.
2. **Given** a habit creation with an empty or overlong name, an unsupported activity type or an
   unsupported visibility, **When** it reaches the service, **Then** it is rejected with a
   field-level message and nothing is saved.
3. **Given** a member's own habit, **When** they change its name, description or visibility,
   **Then** the change is saved and shown in the list.
4. **Given** a member's own habit, **When** they try to change its activity type, **Then** the
   change isn't offered, and the service refuses it if requested directly. The type stays fixed
   so that history and later analytics stay consistent.
5. **Given** a member's habit list, **When** they type in the search box or change the activity
   type or status filter, **Then** the list updates as they type, without a separate search
   button. The address bar reflects the filters, so reloading or sharing the link restores them.
6. **Given** a member's active or completed habit, **When** they archive it, **Then** it leaves
   the default list, stays findable through the "archived" status filter, and its activity
   history is kept.
7. **Given** a habit that belongs to someone else, **When** a member tries to read, edit, complete
   or archive it through any route, including calling the service directly, **Then** the request
   is refused. For a habit they can't see, the response doesn't confirm that it exists.

---

### User Story 2 - Log a day as done or missed (Priority: P1)

Each day a member records, for each active habit, whether they did it or missed it. They can do
this from the dashboard, which lists today's active habits with a done and a missed control, or
from the habit itself for one of the last seven days. If they made a mistake, they change the
entry from missed to done or back. The dashboard's progress ring shows how many of today's habits
are done.

**Why this priority**: This is the walkthrough's "mark it missed / done" step and the start of
the platform's event flow (case study flow step 3). Streaks, challenge scores and analytics in
later slices are all computed from these entries.

**Independent Test**: With one active habit, mark today as done from the dashboard and check that
the entry is stored, the progress ring moves and an `ActivityLogged` event reaches the event bus.
Change the entry to missed and check that a second event carries the previous status.

**Acceptance Scenarios**:

1. **Given** a member's own active habit, **When** they mark a day as done or missed, **Then** an
   activity entry for that habit and day is stored with that status and the habit's activity type.
2. **Given** an entry already exists for that habit and day, **When** the member marks the day
   with the other status, **Then** the same entry is updated rather than a second one created, and
   the change records which status it had before.
3. **Given** an entry already exists with status done, **When** the member marks the same day as
   done again, **Then** nothing changes and no event is published.
4. **Given** a day in the future or more than 7 days ago, or a day before the habit was created,
   **When** a member tries to log it, **Then** the request is rejected with a message that says
   which days can be logged.
5. **Given** a completed or archived habit, **When** a member tries to log a day for it, **Then**
   the request is rejected with a message that the habit is no longer active.
6. **Given** a teammate's team-shared habit, or any habit the member doesn't own, **When** the
   member tries to log a day for it, **Then** the request is refused. Only a habit's owner logs
   its entries.
7. **Given** the habit service can't be reached, **When** a member tries to log a day, **Then**
   nothing is stored, and the member sees a message to try again rather than a server error.
8. **Given** a member with active habits, **When** they open the dashboard, **Then** they see each
   active habit with today's status (done, missed or not logged yet), and a progress ring showing
   today's done entries out of their active habits.

---

### User Story 3 - Mark a whole habit as completed (Priority: P1)

When a member has achieved a goal for good, for example "Run a 10 km race", they mark the whole
habit as completed. It moves to the completed status, stops accepting new entries and keeps its
history.

**Why this priority**: This is the walkthrough's "mark it completed" step, which the system
design separates from a single day's `done` (Q4). Badges and analytics in later slices react to it.

**Independent Test**: Complete an active habit and check that its status is completed, that
logging a new day for it is refused, and that a `HabitCompleted` event reaches the event bus.

**Acceptance Scenarios**:

1. **Given** a member's own active habit, **When** they mark it as completed, **Then** its status
   becomes completed, the date it was completed is recorded, and it shows as completed in the list.
2. **Given** a completed habit, **When** anyone tries to complete it again or set it back to
   active, **Then** the request is rejected. Completion is final.
3. **Given** an archived habit, **When** its owner tries to complete it, **Then** the request is
   rejected.

---

### User Story 4 - See my activity history (Priority: P2)

A member looks back over what they have logged: a list of their entries, newest first, showing the
day, the habit, its activity type and the status. They filter it by activity type, status, habit
and date range, and the list reacts immediately.

**Why this priority**: It closes the loop on logging and provides the case study's reactive
"activity type" and "date range" filters. Logging (Story 2) works without it, so it is P2.

**Independent Test**: Log several days across two habits of different activity types, then check
that each filter, and their combination, returns exactly the matching entries, and that the
address bar restores the filters after a reload.

**Acceptance Scenarios**:

1. **Given** a member with logged entries, **When** they open their activity history, **Then**
   they see their own entries from the last 30 days, newest first, a page at a time.
2. **Given** the history view, **When** they change the activity type, status, habit or date range
   filter, **Then** the list updates immediately to the matching entries, and the address bar
   reflects the filters.
3. **Given** a date range whose end is before its start, or that spans more than one year,
   **When** it is requested, **Then** it is rejected with a clear message.
4. **Given** entries for a habit that was later archived or completed, **When** the member views
   their history, **Then** those entries still appear with the habit's name.
5. **Given** any request for another person's entries, by any identifier or filter, **When** it
   reaches the service, **Then** only the caller's own entries are ever returned.

---

### User Story 5 - See my team's shared habits (Priority: P3)

A member sees the habits their teammates have chosen to share with the team: the name, the
activity type and the status. This shows what the team is working on without exposing anyone's
private goals or day-by-day records.

**Why this priority**: The case study asks for "team-shared and private wellness goals". This
story makes the shared half visible. It is small, and nothing else depends on it.

**Independent Test**: As user A, create a team-shared and a private habit. As user B in the same
team, check that only the team-shared habit is listed, with no day-by-day entries. As user C in
another team, and as a manager or administrator who isn't a member of that team, check that
neither habit is listed.

**Acceptance Scenarios**:

1. **Given** a teammate's team-shared habit, **When** a member opens the team habits list,
   **Then** they see its name, description, activity type and status, and nothing about its
   activity entries.
2. **Given** a private habit, **When** anyone other than its owner lists or requests habits,
   **Then** it never appears.
3. **Given** a team-shared habit, **When** a user from another team requests it or lists team
   habits, **Then** it never appears, whatever their role. This includes a manager whose managed
   team is that team but who isn't a member of it, and administrators.
4. **Given** a team-shared habit that its owner changes to private, **When** a teammate next loads
   the team habits list, **Then** the habit is no longer there.
5. **Given** a team-shared habit that its owner archives, **When** a teammate loads the team habits
   list, **Then** it is no longer listed.

---

### Edge Cases

- **Calendar day:** an entry is for a calendar day as the member sees it on their own device, not
  a moment in time. Members in time zones ahead of or behind the platform's clock can still log
  their own "today" (see the logging window in FR-015).
- **One entry per habit per day:** two simultaneous attempts to log the same habit and day,
  for example from two browser tabs, end with exactly one entry. The later one updates it or
  is a no-op.
- **Days with no entry:** a day the member didn't log stays unlogged. It isn't recorded as missed
  automatically. Later slices decide how gaps affect streaks.
- **Logging after completion or archiving:** existing entries stay as they are and can't be
  changed any more. New entries are refused.
- **Visibility change:** changing a habit from team-shared to private, or back, doesn't change its
  entries, which were always private to the owner.
- **Habit limit:** a member can have at most 50 active habits. Creating another one is rejected
  with a message saying so.
- **Text limits:** a habit name is 1 to 80 characters after trimming, and a description up to 500
  characters. Input outside the limits gets a field-level message, never a server error.
- **Duplicate names:** a member may have two habits with the same name. Habits are identified by
  their identifier, not their name.
- **Event bus unavailable:** habit changes and entries are still accepted and stored. Their events
  are published once the bus is reachable again, and none is lost when a service restarts in
  between. The bus doesn't guarantee delivery order, so consumers in later slices must not rely
  on it. Each `ActivityLogged` event carries the entry's previous status and the time of the
  change to help them.
- **Event published twice:** if publishing is interrupted at an unlucky moment, an event may reach
  the bus more than once. Every copy carries the same event identifier, so consumers in later
  slices can discard the repeat (constitution Principle IV).
- **Session expires mid-action:** the action is refused as unauthenticated and the app sends the
  member to sign in, as slice 3 already does.
- **Deactivated member:** their habits and entries stay stored. Their session works until it
  expires, as slice 3 states.
- **Habit name in history after a rename:** the history shows the habit's current name.

## Requirements *(mandatory)*

### Functional Requirements

**Habits**

- **FR-001**: Any signed-in member, whatever their role, MUST be able to create habits with a
  name, an optional description, an activity type and a visibility.
- **FR-002**: The activity type MUST be one of a fixed, platform-wide list: exercise, hydration,
  sleep, mindfulness and nutrition. The list MUST be defined once, and every part of the platform
  that shows or checks activity types MUST use it.
- **FR-003**: The visibility MUST be either private (the owner only) or team-shared (the owner's
  team). A new habit is private unless the member chooses otherwise.
- **FR-004**: A habit's owner MUST be able to change its name, description and visibility while it
  is active or completed. The activity type MUST NOT change after creation.
- **FR-005**: A habit MUST have exactly one status: active, completed or archived. The allowed
  changes are active → completed, active → archived and completed → archived. No other change is
  allowed.
- **FR-006**: Completing a habit MUST record the day it was completed. Completed and archived
  habits MUST NOT accept new or changed activity entries.
- **FR-007**: Members MUST be able to list their own habits a page at a time, newest first,
  searching by name and filtering by activity type and status. By default the list shows active
  and completed habits.
- **FR-008**: A member MUST NOT have more than 50 active habits.
- **FR-009**: Name and description MUST be limited to 1–80 characters (after trimming) and 0–500
  characters.

**Who can see habits** (constitution Principle I)

- **FR-010**: A private habit MUST be readable only by its owner.
- **FR-011**: A team-shared habit MUST be readable by its owner and by members of the owner's
  team only, and only while it is active or completed. Teammates see its name, description,
  activity type and status. They MUST NOT see its activity entries or who owns it.
- **FR-012**: Managers and administrators MUST get no other person's habit through any operation,
  except a team-shared habit of the team they belong to, exactly as any other teammate does.
  Managing a team MUST NOT grant access to that team's habits.
- **FR-013**: Only a habit's owner MUST be able to change, complete or archive it. Requests about a
  habit the caller can't read MUST get the same response as for a habit that doesn't exist.

**Activity entries**

- **FR-014**: A habit's owner MUST be able to log a day for their own active habit with the status
  done or missed. There MUST be at most one entry per habit per day.
- **FR-015**: An entry's day MUST NOT be later than the member's current day or earlier than 7 days
  before it, and MUST NOT be earlier than the day the habit was created. The app MUST offer
  exactly those days. The service MUST accept the member's current day for every time zone. It
  therefore enforces the window with one day's tolerance on its own clock at each end: from 8 days
  before to 1 day after its own date, and not before the day before the habit's creation date.
- **FR-016**: Logging a day that already has an entry MUST update that entry's status and record
  the previous status. Logging the status it already has MUST change nothing.
- **FR-017**: Before storing an entry, the Event Tracking service MUST confirm with the Habit
  service, on behalf of the caller, that the habit exists, belongs to the caller and is active. It
  MUST take the habit's activity type from that answer, not from the caller. If Habit can't be
  reached or doesn't answer in time, the entry MUST NOT be stored, and the caller MUST get a
  "try again" response.
- **FR-018**: Each entry MUST record the owner, the owner's team, the habit, the habit's activity
  type, the day, the status, the previous status (when it was changed) and when it was last
  changed.
- **FR-019**: Members MUST be able to list their own entries a page at a time, newest day first,
  filtered by activity type, status, habit and date range. The date range defaults to the last 30
  days, and MUST NOT end before it starts or span more than one year.
- **FR-020**: Activity entries MUST be readable only by their owner, through every operation and
  for every role (constitution Principle I).

**Events** (constitution Principles III and IV, system design section 4.3 and D10)

- **FR-021**: Creating a habit MUST publish `HabitCreated`. Archiving a habit MUST publish
  `HabitArchived`. Completing a habit MUST publish `HabitCompleted`. Storing a new entry, or
  changing an entry's status, MUST publish `ActivityLogged`. Edits to name, description or
  visibility MUST publish nothing, because the event catalog defines no event for them.
- **FR-022**: Each event MUST be recorded in the same all-or-nothing step as the change it
  announces. A change MUST NOT be stored without its event, and an event MUST NOT be published for
  a change that wasn't stored.
- **FR-023**: Recorded events MUST be published to the event bus after the change is stored, and
  MUST NOT delay the member's response. They MUST eventually be published even if the bus or the
  service was unavailable for a while, and MUST be retried until they are accepted.
- **FR-024**: Every event MUST use the platform's event envelope (event identifier, schema
  version, time it occurred, correlation identifier and trace context) and the fields listed for
  it in the system design's event catalog. Re-publishing an event MUST keep its event identifier.
- **FR-025**: Events MUST carry only identifiers and categorical fields. A habit's name or
  description MUST NEVER appear in an event (constitution Principle I).
- **FR-026**: The schema of each event published by this slice MUST be committed to the
  repository's event contracts before or alongside its implementation, and contract tests MUST
  check every published event against its schema.
- **FR-027**: The request that caused an event and the event itself MUST share a correlation
  identifier and trace, so an operator can follow an entry from the member's click to the bus.

**Web app**

- **FR-028**: The app MUST provide a habits area for every role, linked from the navigation, with
  the member's habit list and its search and filters, habit creation and editing, completion,
  archiving, the team habits list and the activity history.
- **FR-029**: The dashboard MUST list the member's active habits with today's status and done and
  missed controls, and MUST show today's progress (done entries out of active habits) in the
  library's progress ring.
- **FR-030**: Search and filter controls MUST react to input immediately and MUST be reflected in
  the address bar, so reloading or sharing a link restores the same view.
- **FR-031**: Forms MUST show field-level validation messages and MUST never show raw server
  errors. When a service is temporarily unavailable, the app MUST say so and offer to retry.
- **FR-032**: Any reusable visual element this slice adds, such as a habit card or a status badge,
  MUST live in the shared component library and use its design tokens.

**Contracts, privacy and operations**

- **FR-033**: Every Habit and Event Tracking operation MUST be documented in its service's
  published API contract before or alongside its implementation, and contract tests MUST verify
  that each implementation matches it.
- **FR-034**: Authorization tests MUST prove that every habit and entry operation refuses another
  person's private data, refuses another team's shared habits, refuses every write on another
  person's habit, and refuses manager and administrator access to individuals' data.
- **FR-035**: Both services MUST accept the sessions issued by Identity, check them on every
  operation, and identify the member, their team and their role only from the session. The call
  from Event Tracking to Habit MUST carry the member's own session, so that Habit applies its own
  rules. This is the first end-to-end use of a session by another service (slice 3, SC-004).
- **FR-036**: Logs, metrics and error messages from this slice MUST identify people and habits
  only by opaque identifiers. They MUST NOT contain habit names, descriptions or session tokens.
- **FR-037**: Each service MUST keep its data in its own store. Event Tracking MUST NOT read Habit's
  data except through Habit's published operations (constitution Principle II).
- **FR-038**: The slice MUST run end to end on the local platform with one start command. The
  README and the walkthrough MUST describe creating a habit, logging done and missed, completing
  a habit and viewing history. An automated local check MUST prove that logging an entry
  publishes its event to the bus.

### Key Entities

- **Habit:** a member's wellness goal. It has an opaque identifier, an owner, the owner's team, a
  name, an optional description, an activity type (fixed once created), a visibility (private or
  team-shared), a status (active, completed or archived), when it was created, and when it was
  completed or archived. It belongs to the Habit service.
- **Activity type:** a category from the fixed, platform-wide list (exercise, hydration, sleep,
  mindfulness, nutrition). Challenges and analytics in later slices group by it.
- **Activity entry:** one day's task for one habit. It has an opaque identifier, the owner, the
  owner's team, the habit, the habit's activity type, the day, the status (done or missed), the
  previous status when it was changed, and when it was last changed. There is at most one per
  habit per day. It belongs to the Event Tracking service.
- **Recorded event:** an announcement of a change, stored by the service that made the change
  together with that change, and published to the event bus afterwards. It has an event
  identifier, a type, its envelope fields, its categorical data, and whether and when it was
  published.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A newly registered member can create their first habit and mark today as done from
  the dashboard in under 1 minute, on the first attempt, with no help beyond the pages themselves.
- **SC-002**: An evaluator following the README completes the walkthrough's "create Activity →
  mark it missed / done / completed" steps on a fresh local installation in under 5 minutes.
- **SC-003**: 95% of day-logging actions complete in under 2 seconds, including the check with the
  habit service, with 50 members logging at once on the local platform.
- **SC-004**: In the automated tests, 100% of accepted changes that the event catalog covers
  produce exactly one recorded event, and each reaches the event bus within 10 seconds while the
  bus is available.
- **SC-005**: When the event bus is unavailable for 2 minutes while members keep logging, every
  change made in that time is still stored, and every one of its events reaches the bus within 1
  minute of the bus returning, with none lost across a service restart.
- **SC-006**: 100% of attempts in the automated authorization tests to read another person's
  private habit or any of their entries, to read another team's shared habit, or to change
  another person's habit are refused, for every role.
- **SC-007**: A search of every event and every log entry produced by the full test suite and a
  walkthrough run finds zero habit names, descriptions or session tokens.
- **SC-008**: Filter and search changes on the habit list and the activity history update the
  visible results within 1 second, and reloading the page restores exactly the same view.

## Assumptions

- **Habits are daily:** the case study and the system design measure streaks in consecutive days,
  so a habit is something done once per day. Weekly targets, counts per day (such as "8 glasses")
  and reminder schedules are out of scope. A member can write a target into the name or
  description.
- **Only the owner logs a habit:** team-shared means visible to the team, not jointly tracked. This
  follows the system design, where Habit tells Event Tracking who owns the habit and Event
  Tracking accepts entries from the owner only (sections 4.2 and 4.4). Team-level progress comes
  from challenges (slice 6) and team aggregates (slice 7).
- **Teammates don't see who owns a shared habit:** sessions carry no display names, and no service
  offers a member directory to non-administrators (slice 3). A shared habit is shown as a
  teammate's, without a name. Showing owners would need a new Identity operation, which is out of
  scope.
- **The activity type list:** exercise, hydration, sleep, mindfulness and nutrition. The system
  design's examples plus nutrition. Members can't add types. Extending the list later means
  changing it in its one defined place and in the contracts.
- **Missed is recorded by the member:** there is no automatic "missed" for days left unlogged,
  because that would need a scheduled job and a definition of each member's day end.
- **Logging window:** the last 7 days, including today. It lets members catch up after a weekend
  or a short absence, while keeping late changes from rewriting old streaks and challenge scores.
- **No deletion:** habits are archived, not deleted, and entries can be changed but not removed.
  This keeps history, events and later analytics consistent. Erasing a person's data is out of
  scope for the assignment.
- **No streaks in this slice:** streak values are computed by the streak processor in slice 5 and
  read from Event Tracking then. This slice shows only entries and today's progress.
- **Events are published but not yet consumed:** the event bus routing rules and every consumer
  arrive in slices 5 to 8. Locally, the bus stand-in from slice 2 accepts and logs each event,
  which is how this slice demonstrates publishing. Consumer idempotency is those slices' concern.
  This slice guarantees unique, stable event identifiers.
- **Edits publish nothing:** renaming a habit or changing its visibility isn't in the event
  catalog, and no planned consumer needs it. The Notification service's reminder projection
  (slice 8) uses only `HabitCreated` and `HabitArchived`.
- **Today's progress is computed from the member's own data:** the dashboard ring counts the
  member's own entries for today. Wider analytics (weekly trends, team aggregates) belong to the
  Insight service in slice 7.
- **Dependencies:** this slice relies on slice 2's session checks, error format, correlation,
  logging, health checks, local event bus stand-in, app shell and component library, and on
  slice 3's sessions and sign-in. The Habit and Event Tracking services each use only their own
  database.
