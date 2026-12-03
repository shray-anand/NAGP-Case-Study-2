# Feature Specification: Challenges, Leaderboards and Badges

**Feature Branch**: `005-challenges-leaderboards-badges`

**Created**: 2026-12-01

**Status**: Draft

**Input**: User description: "Slice 6: challenges, leaderboards and badges. Teams run time-boxed
challenges that members join. Activity logged against a challenge's habits advances progress through
a challenge-processor Lambda on the event pipeline. A leaderboard ranks participants, and badge rules
award milestones. Managers see only aggregated team standings, never one person's wellness data."

Slices 4 and 5 let a member log their habits and see their own streaks. Nothing yet gives them a
reason to do it *together*. This slice adds the competitive half of the case study:
- An administrator sets up a **challenge**: a time-boxed competition on one activity type, such as
  "exercise on 15 of the 30 days in January".
- Members join it. Each done day they log for a habit of that activity type moves them toward the
  challenge's target, and moves their **team** up the **leaderboard**.
- Along the way, members earn **badges** for milestones such as a first logged day, a week-long
  streak or reaching a challenge target.

The system design already fixes:
- Who creates challenges: administrators create them. Members of every team join them themselves
  (sections 2 and 13, Q5).
- What a leaderboard ranks: **teams, not people**. A challenge is a team competition, and the
  leaderboard shows team-level scores only, with no individual ranking (section 5, Q6). The
  description's "ranks participants" is read here as "ranks the participating teams".
- The flow: progress and badges are computed by an asynchronous consumer inside the Challenge
  service's boundary, never in the member's request (constitution Principle IV, section 4.4).
- The events and their fields: `ChallengeJoined`, `ChallengeProgressUpdated` and `BadgeAwarded`, and
  the consumer's inputs `ActivityLogged`, `StreakUpdated` and `HabitCompleted` (section 4.3).
- How the consumer knows who joined: it keeps its own copy of enrollments, built from
  `ChallengeJoined`, and never reads the Challenge service's relational store (D14).
- Badge rules: defined once, as static rules kept with the Challenge service and shared by its API
  and its consumer (section 2).
- The minimum group size for any team aggregate: 3 (section 13, Q7, and constitution Principle I).

This spec doesn't reopen any of them.

**Actors:**
- **Member:** any signed-in user, whatever their role, taking part in challenges as a member of their
  own team. Every user belongs to exactly one team (slice 3).
- **Administrator:** creates challenges. When they join one, they take part as a member like
  everyone else.
- **Manager:** sees the same team standings as everyone else. Named mainly to state what they must
  *not* see: any one person's progress, enrollment or badges.
- **Operator:** whoever runs the platform and follows events through it (slice 5).
- **Evaluator:** a grader who runs the submission locally and follows the walkthrough.

## Clarifications

### Session 2026-12-02

- Q: How should teams be ordered on a challenge leaderboard? → A: By percent complete: the average
  of each participant's progress toward the target, each capped at 100%. Total counted days is shown
  but doesn't decide the rank (FR-009, FR-015).
- Q: Which done days count toward a member's challenge progress? → A: Days from the later of the
  join date and the start date up to the end date, including a join-day entry logged before joining.
  The processor keeps each member's day statuses only while slice 4's logging window can still
  change them, so it holds about a week of data, including for members who haven't joined anything
  (FR-008).
- Q: Can a member join when too few days remain to reach the target? → A: No. Joining is refused
  once the days left, counting the member's today, are fewer than the target, so the last day to
  join is the end date minus the target plus one. The app shows that day on every challenge and
  explains a refusal (FR-005).
- Q: Can an administrator undo a challenge created by mistake? → A: They can delete it while nobody
  has joined it, and they fix a typo by deleting and creating it again. After the first join it can't
  be deleted or changed. No event is published, because nothing downstream knows about it yet
  (FR-003).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Administrator sets up a challenge (Priority: P1)

An administrator opens the administration area and creates "January Move": activity type exercise,
from 1 to 31 January, with a target of 15 done days per participant, and a short description. The
challenge appears in every member's challenge list as upcoming, and becomes active on 1 January.

**Why this priority**: Without a challenge there is nothing to join, score or rank. It is the
smallest piece that makes the rest of the slice testable.

**Independent Test**: Sign in as the initial administrator, create a challenge starting today and
one starting next week, and check that both appear in a member's challenge list with the right
status (active and upcoming). Check that a member's or manager's session is refused when it tries
to create a challenge, and that invalid input (an end before the start, a start in the past, a
target larger than the number of days) is rejected with a message naming the field.

**Acceptance Scenarios**:

1. **Given** a signed-in administrator, **When** they create a challenge with a name, a description,
   an activity type, a start date, an end date and a target, **Then** it is saved and shown to every
   signed-in user in the challenge list.
2. **Given** a challenge whose start date is after today, **When** anyone views it, **Then** its status
   is upcoming. From its start date to its end date it is active, and after its end date it is ended.
3. **Given** a member or a manager, **When** they try to create a challenge through any route,
   including calling the service directly, **Then** the request is refused and nothing is created.
4. **Given** invalid input, such as a missing name, an end date before the start date, a start date
   in the past, a challenge longer than 90 days, or a target of zero or more than the challenge's
   number of days, **When** the administrator submits it, **Then** nothing is created and each
   problem is reported against its field.
5. **Given** a challenge nobody has joined, **When** an administrator deletes it, **Then** it
   disappears from every challenge list. **Given** a challenge with at least one participant,
   **When** an administrator tries to delete it, **Then** the request is refused and the challenge is
   unchanged. Members and managers can't delete challenges through any route.

---

### User Story 2 - Member finds and joins a challenge (Priority: P1)

A member opens Challenges and narrows the list to active exercise challenges this month. They open
"January Move", read what it asks for, and join. From now on, each day they mark one of their
exercise habits as done counts toward their target of 15. If they have no exercise habit yet, the
page tells them so and offers to create one.

**Why this priority**: "Employee signs in and joins a wellness challenge" is step 1 of the case
study's end-to-end flow. Joining is also what puts a member's activity into a team score.

**Independent Test**: As a member, filter the challenge list by status, activity type and date
range and check that the list and the page address follow each change without a reload. Join an
active challenge and check that it shows as joined, that joining again changes nothing, and that a
`ChallengeJoined` event reached the bus. Check that a challenge past its last day to join, or ended,
can't be joined.

**Acceptance Scenarios**:

1. **Given** the challenge list, **When** the member changes the status filter (upcoming, active,
   ended), the activity type filter or the date range, **Then** the list shows only the matching
   challenges at once, and the filters are kept in the page address so the view can be reloaded or
   shared.
2. **Given** an upcoming or active challenge the member hasn't joined, on or before its last day to
   join, **When** they join it, **Then** they are enrolled as a member of their own team and the
   challenge shows as joined.
3. **Given** a challenge the member has already joined, **When** they join again, for example from
   a second tab, **Then** nothing changes and they are told they are already taking part.
4. **Given** a challenge whose remaining days, counting the member's today, are fewer than its
   target, including any ended challenge, **When** a member tries to join it through any route,
   **Then** the request is refused, and the app explains that the target can no longer be reached.
5. **Given** a joined challenge whose activity type none of the member's active habits has, **When**
   they view it, **Then** the page says that no habit of theirs counts toward it yet and links to
   creating one.

---

### User Story 3 - Progress counts and the team leaderboard (Priority: P1)

The member marks their exercise habit as done today. Within a few seconds the challenge page shows
their own progress (1 of 15 days) and their team's updated standing on the leaderboard. The
leaderboard lists the participating teams by how far they are toward the target, with each team's
number of participants and total done days, and never a person's name or score. A manager opening
the same challenge sees exactly the same leaderboard: the standings of teams, nobody's personal
progress.

**Why this priority**: It is the visible result of the slice and the case study's step 5 ("Lambda
… triggers challenge progress updates"). It is also where Principle I is most at risk, because a
leaderboard is a team aggregate built from individual activity.

**Independent Test**: With three members of one team and three of another enrolled (past days
seeded on the bus, see Assumptions), mark days as done through the app and the API and check that:
- each member's own progress and the leaderboard update within a few seconds;
- a `ChallengeProgressUpdated` event reached the bus for each change in a team's standing;
- a team with fewer than 3 participants appears without a score and unranked;
- no read, for any role, returns another person's progress or enrollment.
Then deliver the same events again, in a shuffled order and with repeats, and check that every score
is unchanged and no extra event was published.

**Acceptance Scenarios**:

1. **Given** a member enrolled in an active challenge, **When** they mark a habit of the challenge's
   activity type as done on a day inside the challenge, **Then** their own progress counts that day
   and their team's score includes it, within a few seconds and without a page reload.
2. **Given** a member with two habits of the challenge's activity type, **When** both are done on the
   same day, **Then** that day counts once.
3. **Given** a counted day, **When** the member changes it to missed and no other habit of that type
   is done that day, **Then** the day stops counting and their own and their team's progress go
   down.
4. **Given** a done day before the member's join date, before the challenge's start or after its end,
   or a done day for a habit of another activity type, **When** it is processed, **Then** it doesn't
   count.
5. **Given** a challenge's leaderboard, **When** anyone views it, **Then** it lists every team with
   at least one participant, ranked by percent complete, showing each ranked team's percent complete,
   total counted days and number of participants, and no individual's name, progress or rank.
6. **Given** a team with fewer than 3 participants, **When** the leaderboard is shown, including to
   members of that team, **Then** the team appears as "not enough participants yet", with no score,
   percent or participant count, and isn't ranked.
7. **Given** another person's progress or enrollment, **When** a member, a manager or an administrator
   asks for it through any route, including calling the service directly, **Then** nothing about it
   is returned, and the response doesn't confirm whether that person joined.
8. **Given** an event that has already been processed and whose resulting events, if any, the bus
   has accepted, **When** it is delivered again, **Then** no score changes and nothing is published.
9. **Given** changes to the same member's days arriving in any order, **When** all have been
   processed, **Then** every score is the one the member's entries, as they finally stand, describe.
10. **Given** the progress can't be read for the moment, **When** the member opens the challenge or
    the dashboard, **Then** the rest of the page works and the progress area says it is temporarily
    unavailable.

---

### User Story 4 - Earn badges for milestones (Priority: P2)

A member logs their first done day and earns "First step". A week later their streak reaches 7 and
they earn "One week strong". When they reach 15 days in "January Move", they earn "Challenge
finisher". Each badge appears in their own badge collection within a few seconds, with the date it
was earned. Nobody else, including their manager, can see their badges.

**Why this priority**: Badges are named in the case study ("badge rules", "updates badges") and
reward individual effort, but challenges and team standings work without them.

**Independent Test**: For a fresh member, log a first done day, seed a 7-day run on the bus, mark a
habit as completed and reach a challenge's target, and check that each of the four matching badges
appears exactly once in the member's collection and as one `BadgeAwarded` event. Deliver the events
again and check that no badge is awarded twice. Check that no other user, in any role, can read the
member's badges.

**Acceptance Scenarios**:

1. **Given** a member who meets a badge rule, **When** the event that meets it is processed, **Then**
   the badge is added to their collection with the date it was earned, and one `BadgeAwarded` event
   is published.
2. **Given** a member who already holds a badge, **When** they meet its rule again, **Then** nothing
   is awarded and nothing is published.
3. **Given** a member who earned a badge, **When** a later correction means they no longer meet its
   rule, **Then** they keep the badge.
4. **Given** the badge collection page, **When** the member opens it, **Then** they see every badge
   the platform offers, the ones they hold marked with the date earned, and what each one asks for.
5. **Given** another person's badges, **When** any user in any role asks for them through any route,
   **Then** nothing is returned.

---

### Edge Cases

- **Joining late:** only days from the member's join date onward count, even if they later log
  earlier days through the logging window. A member can join only while the remaining days, counting
  their today, are at least the target. On a 30-day challenge with a target of 15, the last day to
  join is day 16, so every participant can still reach 100%.
- **Logging before joining on the same day:** a done day on the join date counts even if the member
  logged it before they joined, for example in the morning before joining in the afternoon.
- **Joining an upcoming challenge:** counting starts on the challenge's start date.
- **Late logging after the end:** a member can still log days inside the challenge, through slice 4's
  7-day logging window, after it has ended, and those days count. The leaderboard of an ended
  challenge therefore says its results are provisional until 10 days after the end date (the
  logging window plus slice 4's one-day tolerances, so "final" is never premature), and final
  after that.
- **Several challenges at once:** a member can join any number of challenges, including several on
  the same activity type. One done day counts toward each of them.
- **Overshooting the target:** a member's progress is capped at 100% of the target in their team's
  percent complete, so one very active member can't make up for teammates. Their done days beyond the
  target still count in the team's total counted days.
- **Private or team-shared habits:** both count. The challenge only sees the activity type and the
  day, never which habit or what it is called.
- **Completed or archived habits:** their days can no longer change (slice 4). Days already counted
  stay counted.
- **Ties:** teams with the same percent complete share a rank.
- **A team falling below 3 participants:** can't happen, because members can't leave a challenge.
  A team that reaches 3 participants becomes ranked from then on.
- **Deactivated members:** their enrollment and the days already counted stay, so team scores don't
  drop when someone leaves the company.
- **Team changes:** a member's team is fixed at registration (slice 3), so their contributions always
  go to the team they joined with.
- **Badge thresholds crossed by a jump:** a late-logged day can join two runs and lift a streak from
  5 to 9. A badge is awarded when its threshold is reached or passed, so the 7-day badge isn't skipped.
- **Milestones from before this slice:** done days and streaks from before this slice was deployed
  aren't replayed. A member's existing streak earns its badge at the next streak change that reaches
  the threshold.
- **Malformed or unknown event:** dead-lettered at once, without retries, as in slice 5.
- **Progress store unavailable:** the consumer fails and the event is retried, then dead-lettered if
  the outage outlasts the retries. Members can still log days and join challenges, because neither
  waits for the consumer.
- **Two administrators create the same challenge:** challenge names don't have to be unique; each is
  a separate challenge. A duplicate nobody has joined can be deleted.
- **Deleting while someone joins:** if an administrator deletes a challenge at the moment its first
  member joins, either the delete succeeds and the join is refused as "no such challenge", or the
  join succeeds and the delete is refused. Never both.
- **Opening a deleted challenge:** a member who follows a link to a deleted challenge gets the same
  "not found" page as for a challenge that never existed.
- **Empty states:** a challenge nobody has joined shows an empty leaderboard with an invitation to
  join. A member with no badges sees the full catalog with none earned.

## Requirements *(mandatory)*

### Functional Requirements

**Challenges** (system design sections 2 and 3.1)

- **FR-001**: Only administrators MUST be able to create a challenge, enforced by the service on
  every request. A challenge has a name (1–80 characters), an optional description (up to 500
  characters), one activity type from the platform's fixed list, a start date, an end date and a
  target.
- **FR-002**: The start date MUST NOT be before the administrator's today. The end date MUST be on
  or after the start date, and a challenge MUST last at most 90 days. The target MUST be a whole
  number of done days per participant, from 1 to the challenge's number of days.
- **FR-003**: A challenge's status MUST be derived from the calendar: upcoming before its start date,
  active from its start date to its end date inclusive, and ended after its end date. Once created, a
  challenge's name, description, activity type, dates and target MUST NOT change. An administrator
  MUST be able to delete a challenge that nobody has joined; once anyone has joined, deleting it MUST
  be refused. When a delete and a first join happen at the same time, exactly one of them MUST
  succeed. Deleting publishes no event.
- **FR-004**: Every signed-in user MUST be able to list and view challenges, with their status and
  their last day to join (FR-005). The
  list MUST be filterable by status, by activity type and by a date range (challenges whose dates
  overlap it), and MUST be paged.

**Enrollment**

- **FR-005**: Any signed-in user MUST be able to join a challenge, as a member of their own team, up
  to and including its last day to join: the end date minus the target plus one, judged on the
  member's own calendar day. Joining after that day, including joining an ended challenge, MUST be
  refused with a reason saying the target can no longer be reached. A user MUST NOT be enrolled in
  the same challenge more than once. Joining again MUST succeed without change and say so.
- **FR-006**: Joining MUST publish one `ChallengeJoined` event carrying the challenge, the member,
  their team, the activity type, the start and end dates, the target and the join date (FR-008),
  and no challenge name or description. It MUST be recorded in the same all-or-nothing step as the enrollment (system design
  section 4.3, outbox).
- **FR-007**: A member MUST be able to see which challenges they have joined. Members MUST NOT be able
  to leave a challenge in this slice.

**Progress and scoring** (Principle IV)

- **FR-008**: A member's progress in a challenge MUST be the number of distinct calendar days, from
  the later of their join date (their own calendar day when they joined) and the challenge's start
  date up to the challenge's end date, on
  which at least one of their habits of the challenge's activity type is done, as their entries
  currently stand. A day on the join date MUST count even if it was logged before joining.
- **FR-009**: A team's standing in a challenge MUST consist of:
  - its number of participants;
  - its total counted days, the sum of its participants' progress;
  - its percent complete, the average over its participants of each one's progress divided by the
    target, each capped at 100%.
- **FR-010**: Progress and team standings MUST be computed by an asynchronous consumer of
  `ChallengeJoined` and `ActivityLogged`, never in the member's request to log a day or to join
  (Principle IV). The result MUST be the same whatever order events arrive in and however often each
  is delivered. When two changes to the same habit and day disagree, the one that happened later
  MUST win.
- **FR-011**: When a processed event changes a team's number of participants, total counted days
  or percent complete, the consumer MUST publish exactly one `ChallengeProgressUpdated` carrying
  the challenge, the team, the total counted days, the percent complete and the number of
  participants. When none of them changed, it MUST publish nothing.
- **FR-012**: The consumer MUST use slice 5's shared consumer foundations: envelope and schema checks,
  repeat detection recorded in the same all-or-nothing step as the state change, events published
  from that same step, dead-lettering, structured logging and trace propagation.
- **FR-013**: The consumer MUST belong to the Challenge service's boundary and use only the Challenge
  service's own high-throughput stores (Principle II, D9, D14). It MUST NOT read the Challenge
  service's relational store or call any service.
- **FR-014**: The routing rules MUST add delivery of `ActivityLogged`, `StreakUpdated`,
  `HabitCompleted` and `ChallengeJoined` to the challenge consumer, in the single routing definition
  from slice 5. The existing delivery of `ActivityLogged` to the streak consumer MUST be unchanged.

**Leaderboard** (Principle I, system design section 5)

- **FR-015**: Every signed-in user MUST be able to read a challenge's leaderboard. It MUST list every
  team with at least one participant. Teams with 3 or more participants MUST be ranked by percent
  complete, with equal values sharing a rank, and show their percent complete, total counted days and
  number of participants.
- **FR-016**: A team with fewer than 3 participants MUST appear on the leaderboard without any score,
  percent or participant count, and unranked, for every reader including that team's own members.
  The suppression MUST be applied by the service, not the app.
- **FR-017**: The leaderboard MUST NOT contain any individual's identity, progress or rank. The
  service MUST NOT offer any operation that lists who has joined a challenge.
- **FR-018**: The leaderboard of an ended challenge MUST say whether its results are provisional
  (while days inside the challenge can still be logged: up to 9 days after the end date, which
  covers slice 4's 7-day logging window and its tolerances) or final (from 10 days after the end
  date), and MUST show the date they become final.

**Own progress and privacy**

- **FR-019**: A member MUST be able to read their own progress in each challenge they joined: counted
  days, target and percent complete.
- **FR-020**: A member's enrollment, progress and badges MUST be readable only by that member,
  through every operation and for every role. A request about another person MUST get the same
  response as one about a person with no data, and MUST NOT reveal whether they joined or hold a
  badge.
- **FR-021**: Progress, leaderboard and badge reads MUST answer from the Challenge service's own
  stores. If a store can't be reached, the read MUST return a "try again" response.

**Badges**

- **FR-022**: The badge catalog and its rules MUST be defined once, as static rules kept with the
  Challenge service, and used both by the consumer that awards badges and by the read side that
  describes them. Every rule MUST be tested against shared example cases. The initial catalog is:
  - **First step:** the member's first done day on any habit (`ActivityLogged`).
  - **One week strong:** a habit's longest streak reaches 7 days (`StreakUpdated`).
  - **Thirty-day habit:** a habit's longest streak reaches 30 days (`StreakUpdated`).
  - **Goal achieved:** the member marks a habit as completed for the first time (`HabitCompleted`).
  - **Challenge finisher:** the member's progress reaches the target in any challenge.
- **FR-023**: Each badge MUST be awarded at most once per member, when its threshold is reached or
  passed, and MUST NOT be withdrawn by a later correction. Each award MUST publish exactly one
  `BadgeAwarded` carrying the member and the badge.
- **FR-024**: A member MUST be able to read their badge collection: every badge in the catalog, with
  its name and what it asks for, and for the ones they hold, the date earned.

**Web app**

- **FR-025**: The app MUST offer a challenge list with the status, activity type and date range
  filters, reacting to each change without a reload and keeping the filters in the page address; a
  challenge page with its details, a join action, the member's own progress if they joined, and the
  leaderboard; a badge collection page; and, for administrators only, a page to create challenges
  and delete those nobody has joined.
  Navigation to the administrator page MUST be shown to administrators only.
- **FR-026**: The dashboard MUST show the member's active joined challenges, each with their own
  progress and their team's standing (the case study's "personal goals and team progress widgets").
- **FR-027**: After a member logs a day or joins, the app MUST keep showing the previous progress and
  re-read it about once a second, without a page reload, until it changes or 10 seconds have passed,
  as for streaks in slice 5. The app MUST NOT compute progress, standings or badges itself.
- **FR-028**: The leaderboard table, the progress ring, the progress card and any badge display MUST
  be components in the shared component library and use its design tokens (constitution, platform
  constraints).
- **FR-029**: If progress, standings or badges can't be loaded, the app MUST show the rest of the
  page normally and mark only the affected area as temporarily unavailable.

**Contracts, privacy and operations**

- **FR-030**: The Challenge service's operations and the `ChallengeJoined`, `ChallengeProgressUpdated`
  and `BadgeAwarded` event schemas MUST be committed to the repository's contracts before or
  alongside their implementation. Contract tests MUST check every published event and every
  operation against them.
- **FR-031**: Authorization tests MUST prove that no member, manager or administrator can read
  another person's enrollment, progress or badges through any operation, that only administrators
  can create or delete challenges, and that no leaderboard reveals a team score below the minimum group size.
- **FR-032**: Events MUST carry identifiers and categorical fields only: never a challenge name or
  description, a habit name or a badge's display text. Logs, metrics, traces, dead-lettered events
  and error messages MUST identify people, habits and challenges only by opaque identifiers.
- **FR-033**: Every event the consumer publishes MUST carry the correlation identifier and trace
  context of the event that caused it, so an operator can follow one logged day from the request to
  the progress and badge events.
- **FR-034**: The slice MUST run end to end on the local platform with one start command. Automated
  local checks MUST prove that joining and logging a day produce a `ChallengeProgressUpdated` and a
  matching leaderboard and own-progress read, that a milestone produces a `BadgeAwarded` and a
  matching badge read, and that no challenge name, habit name or session token reaches the logs or
  events. The README MUST describe challenges, leaderboards and badges and the walkthrough steps for
  them.

### Key Entities

- **Challenge:** a time-boxed team competition: name, description, activity type, start date, end
  date, target (done days per participant), who created it and when. Its status is derived from the
  dates. Owned by the Challenge service, in its relational store.
- **Enrollment:** one member's participation in one challenge: the member, their team, the challenge
  and the join date. At most one per member per challenge. Owned by the Challenge service, in its
  relational store, and published as `ChallengeJoined`.
- **Enrollment (consumer's copy):** the challenge consumer's own record of each enrollment, with the
  challenge's activity type, dates and target, built from `ChallengeJoined` (D14).
- **Member progress:** one member's counted days in one challenge, derived from their day statuses
  for the challenge's activity type. Readable only by that member.
- **Day status (consumer's copy):** the consumer's record of whether a member's habit was done or
  missed on a day, with the activity type and the time of the change, so progress can be recomputed
  in any event order. It is kept for every member, joined or not, so a join-day entry logged before
  joining can still count. It expires 10 days after its date, once slice 4's logging window (plus
  its tolerance) no longer allows that day to change, so the consumer never holds more than about
  ten days of anyone's days.
- **Team standing:** one team's participants, total counted days and percent complete in one
  challenge. The only form in which challenge results are shown to anyone but the member themselves.
- **Badge:** an entry in the static catalog: identifier, name, what it asks for, and the rule that
  awards it.
- **Badge award:** a badge a member holds, with the date it was earned. Readable only by that member.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After a member marks a day as done in a challenge they joined, their own progress and
  their team's standing are updated in the app within 5 seconds in 95% of cases on the local
  platform, without reloading the page, with up to 10 members logging at once.
- **SC-002**: A badge earned by a logged day or a completed habit appears in the member's collection
  within 5 seconds in 95% of cases on the local platform.
- **SC-003**: In the automated tests, for every shared example case and for at least 100 shuffled
  orderings with repeated events, every member's progress, every team standing and every badge
  collection equal those computed directly from the final entries. That holds in 100% of runs.
- **SC-004**: Delivering every event of a test run a second time changes zero scores, awards zero
  badges and publishes zero additional events.
- **SC-005**: 100% of attempts in the automated authorization tests to read another person's
  enrollment, progress or badges, to create or delete a challenge without the administrator role, or
  to delete a challenge someone has joined, are refused, for every role.
- **SC-006**: Across the automated tests and a walkthrough run, zero leaderboard responses show a
  score, percent or participant count for a team with fewer than 3 participants.
- **SC-007**: A search of every event, dead-lettered event and log entry produced by the full test
  suite and a walkthrough run finds zero challenge names or descriptions, habit names or session
  tokens.
- **SC-008**: With 100 challenges in the list, the visible list follows each filter change within 1
  second.
- **SC-009**: An evaluator following the README on a fresh local installation, in under 10 minutes:
  creates a challenge as administrator, joins it as a member, marks a day as done, and sees their
  own progress, their team on the leaderboard and their "First step" badge.

## Assumptions

- **Challenges are open to every team:** an administrator doesn't pick participating teams. Any member
  of any team can join, and each team that has participants competes.
- **Teams are ranked by percent complete, not by raw totals:** a raw total would let the largest team
  win every time. Capping each member at 100% of the target rewards teams where everyone takes part.
  The total counted days is still shown, as the team's "score" in the system design's event catalog.
- **The minimum group size of 3 applies to leaderboards:** a team standing is a team aggregate, so
  the constitution's suppression rule applies, with the system design's threshold. With 1 or 2
  participants, a member could subtract their own progress from the team's and learn a teammate's.
- **Targets are per participant and counted in done days:** habits are daily (slice 4), so a
  challenge asks for a number of done days of one activity type within its dates. There are no
  weekly targets, quantities (minutes, glasses) or multi-type challenges.
- **No editing, cancelling or leaving in this slice:** a challenge's rules can't change once members
  have joined under them, and the event catalog has no event for leaving or cancelling. Deleting a
  challenge nobody has joined covers administrator mistakes. Editing a challenge, cancelling one with
  participants and leaving one are left out until a later need appears.
- **Status follows the calendar:** challenge dates are calendar dates. Days count by the member's own
  calendar day, as logged in slice 4. Whether a challenge is upcoming, active or ended, and whether
  its last day to join has passed, is judged on the member's own calendar day, accepted with the same
  one-day tolerance slice 4 and slice 5 use for "today".
- **Badges are never withdrawn:** a milestone, once reached, stays reached, which is what members
  expect from badges in other apps. Corrections still change streaks and progress.
- **Badge thresholds use the longest streak:** a correction can lower a current streak at any time,
  but reaching a threshold even once is the milestone.
- **Data starts with this slice:** done days, streaks and completed habits from before this slice was
  deployed aren't replayed, as in slice 5. A fresh local installation has none.
- **Past days in checks and demos are seeded on the bus:** as in slice 5, the automated checks
  publish valid `ActivityLogged` and `StreakUpdated` events for earlier days of the member's own
  habits straight to the local bus, because slice 4's logging window allows no day before the day
  before a habit was created. At least one day per check goes through the Event Tracking service, so
  the full path from the member's request is covered.
- **Team names come from the Identity service's existing team list:** the leaderboard identifies
  teams by identifier, and the app shows the names it already has from slice 3.
- **Consumers of the new events come later:** `ChallengeProgressUpdated` and `BadgeAwarded` are
  published and recorded in this slice. The Notification service starts consuming them, and
  `ChallengeJoined`, in slice 8; any message it sends about a team standing applies the same minimum
  group size. Team-level badge or challenge figures for managers, if any, come from the Insight
  service in slice 7.
- **Dependencies:** this slice relies on slice 2's component library, app shell and local platform,
  slice 3's sessions, roles, teams and administration area, slice 4's habits, activity types, logging
  window and outbox, and slice 5's routing, shared consumer foundations, dead-letter queue and
  `StreakUpdated`.
