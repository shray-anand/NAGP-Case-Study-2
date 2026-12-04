# Feature Specification: Insights and the Manager View

**Feature Branch**: `006-insights-manager-view`

**Created**: 2026-12-04

**Status**: Draft

**Input**: User description: "Slice 7 from section 11 of docs/architecture/system-design.md: Insights
and the manager view. Build the Insight service (query model, no domain layer per D16) and the
analytics-aggregator Lambda owned by Insight. The Lambda consumes ActivityLogged, StreakUpdated and
HabitCompleted and writes insight-user-daily and insight-team-daily in DynamoDB through
@teampulse/lambda-shared. Insight serves /api/insights/*: a member's own analytics (completion rate,
done/missed counts, streak trend by activity type over a date range) and team aggregates over time
and activity type. Privacy is the main rule: managers see only team aggregates, never an
individual's data, and a team aggregate is suppressed when it has fewer than k = 3 distinct
contributors (one explicit policy class). Frontend: an analytics route for employees (own data) and
a team analytics view for managers and admins, role-based navigation, a new tp-trend-chart Stencil
component with tokens in the library, and reactive filters for activity type and date range. Add
routing rules, tables in infra/local/dynamodb/tables.json, the Lambda's dead-letter queue,
contracts/openapi/insight.yaml, and insights plus insights-load smoke checks. Slice 8
(notifications) is being built in parallel on another branch and changes the event dispatcher's
delivery code (SQS target, scheduled ReminderDue), so this slice only adds routing rules and must
not change the dispatcher's delivery code."

Slices 4 to 6 let a member log their habits, follow their streaks and compete in challenges. What
none of them answers yet is "how am I doing over time?", and nothing gives a manager the one view
the case study builds the product around: **how their team is doing, without seeing any one
person**. This slice adds both:
- Every member gets an **analytics** page about themselves: how often they did what they set out to
  do, day by day and per activity type, and how their streaks grew.
- Managers and administrators get a **team view**: the same kind of trend for a whole team, built
  only from aggregates and withheld wherever too few people contributed to keep anyone anonymous.

The system design already fixes:
- Who owns analytics: the Insight service, as a read-side (query) model with no domain layer of its
  own (sections 3 and 3.1, D16), and its own event consumer, which writes analytics into the
  service's own high-throughput stores (sections 3 and 4.3, D9).
- What the consumer receives: `ActivityLogged`, `StreakUpdated` and `HabitCompleted`, with the fields
  in the event catalog (section 4.3). It publishes nothing.
- Who reads what (section 5): a member's own analytics are readable by that member only; a team's
  aggregates by that team's members, the managers assigned to it and administrators.
- The minimum group size for any team aggregate: **3 distinct contributors** (section 13, Q7, and
  constitution Principle I), applied by one explicit policy in the service (section 3.1).
- The pages: an analytics page and a manager page, with navigation filtered by role (section 8).

This spec doesn't reopen any of them.

**Actors:**
- **Member:** any signed-in user, whatever their role, looking at their own analytics. Every user
  belongs to exactly one team (slice 3).
- **Manager:** a member with the manager role, assigned one team whose aggregates they may view (the
  "managed team", slice 3). It may be their own team or another one.
- **Administrator:** manages the platform and may view the aggregates of any team.
- **Operator:** whoever runs the platform and follows events through it (slice 5).
- **Evaluator:** a grader who runs the submission locally and follows the walkthrough.

## Clarifications

### Session 2026-12-04

- Q: How are combined team figures (all activity types together, totals over a range) protected
  against subtraction that would recover a withheld bucket? → A: They are built only from buckets
  that are themselves shown, so a withheld bucket never contributes to anything a reader sees. Small
  teams show less as a result, in exchange for no withheld bucket ever being recoverable. Buckets stay
  daily (FR-014).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Member sees their own analytics (Priority: P1)

A member opens Analytics. By default it covers the last 30 days and every activity type. At the top
they see how many days they marked as done and as missed, and their completion rate. Below, a trend
chart shows their completion rate day by day, and a second shows their best streak per activity
type growing and resetting. They narrow the view to exercise over the last two weeks; the figures,
the charts and the page address follow at once, so they can bookmark the view.

**Why this priority**: It is the walkthrough's last step ("view analytics") and the case study's
"individual analytics". It needs the consumer and the service, so it proves the whole pipeline on
data only the member sees.

**Independent Test**: As a fresh member with two habits of different activity types, log several
days as done and missed (past days seeded on the bus, see Assumptions), then open Analytics and check
that the counts, the completion rate and every point of the daily series equal what the member's own
activity history shows for the same range and activity type. Change the filters and check that the
view and the page address follow without a reload. Check that the figures reflect a newly logged day
within a few seconds.

**Acceptance Scenarios**:

1. **Given** a member with logged days in the selected range, **When** they open Analytics, **Then**
   they see their done count, missed count and completion rate for the range, and a daily series of
   the same figures, for all activity types together and per activity type.
2. **Given** the analytics page, **When** the member changes the activity type filter or the date
   range, **Then** the figures and charts show only the matching data at once, and the filters are
   kept in the page address so the view can be reloaded or shared with themselves.
3. **Given** a member who marks a day as done, or changes a day from missed to done, **When** they
   open or refresh Analytics a few seconds later, **Then** the day's figures and the range's totals
   include the change, and the previous status no longer counts.
4. **Given** a member's habits of one activity type, **When** they view the streak trend for that
   type, **Then** each day shows the longest run of consecutive done days ending on that day among
   their habits of that type, and the summary shows the longest run within the range and their best
   streak ever for that type.
5. **Given** a member who marks a habit as completed, **When** they view Analytics for a range
   including that day, **Then** the number of habits they completed in the range, per activity type,
   includes it.
6. **Given** a range or activity type with no logged days, **When** the member views it, **Then** the
   page says there is nothing to show yet, with no completion rate (rather than 0%), and points to
   logging a day.
7. **Given** a date range that ends in the future, starts more than 365 days ago, is longer than 90
   days or ends before it starts, **When** it is requested through any route, **Then** it is refused
   with a message naming the problem, and the app never offers such a range.

---

### User Story 2 - Manager sees their team's trends, never a person (Priority: P1)

A manager opens Team view. It shows the team they manage, over the last 30 days: per day and per
activity type, how many members logged, how many days were done and missed, and the team's
completion rate. Where fewer than three members contributed, the chart shows a gap marked "not enough
contributors" instead of figures. Nothing on the page, or in anything the service returns, names a
member, counts a member's days, or lets the manager work out one person's figures. An administrator
opens the same view and picks any team from a list.

**Why this priority**: This is the case study's privacy constraint in its purest form: "managers see
only aggregated team trends, never an individual's wellness data". It is the reason the Insight
service exists, and the constitution's authorization tests ("a manager token MUST be rejected when
requesting an individual's records") are written about it.

**Independent Test**: With a team of four members and a team of two, seed done and missed days on
the bus so that some days have three or more contributors per activity type and some have fewer.
As the first team's manager, read the team's aggregates and check that every bucket with fewer than
3 contributors is withheld, that every shown bucket equals the sum over the contributing members'
entries, and that every combined figure equals the sum of the shown buckets it covers, so no figure
can be combined with others to recover a withheld one. Check that the
second team's view withholds everything. Check that the manager is refused another team's
aggregates and any individual's analytics through every route, that an employee is refused every
team but their own, and that an administrator can read any team.

**Acceptance Scenarios**:

1. **Given** a manager, **When** they open Team view, **Then** they see their managed team's
   aggregates over the selected range: per day and per activity type, the number of contributors,
   the done and missed counts and the completion rate, plus the totals for the range.
2. **Given** a day and activity type with fewer than 3 distinct contributors in the team, **When**
   anyone reads the team's aggregates, **Then** that bucket is returned without any figure, including
   its contributor count, and marked as withheld, for every reader including the team's own members
   and administrators. The withholding is applied by the service, not the app.
3. **Given** withheld buckets in a range, **When** the reader looks at a combined figure (all activity
   types together, or a total over the range), **Then** it is built only from the shown buckets, so
   no withheld bucket can be recovered from the figures shown (FR-014), and the view says that some
   data is withheld to protect individuals.
4. **Given** a manager, **When** they ask for another team's aggregates, or for any person's
   analytics, through any route including calling the service directly, **Then** the request is
   refused and reveals nothing about that team or person.
5. **Given** an employee, **When** they ask for their own team's aggregates, **Then** they get them,
   with the same withholding. **When** they ask for another team's, **Then** they are refused.
6. **Given** an administrator, **When** they open Team view, **Then** they choose any team and see its
   aggregates with the same withholding. They never see an individual's analytics other than their
   own.
7. **Given** a team with fewer than 3 members, or a range in which fewer than 3 members of the team
   logged anything, **When** its aggregates are read, **Then** every bucket is withheld and the view
   explains why rather than showing an empty chart.
8. **Given** a team aggregate response, **When** it is inspected, **Then** it contains no member
   identifier, name or per-member figure, only the team, the buckets and their aggregate figures.

---

### User Story 3 - Analytics follow the event pipeline reliably (Priority: P1)

Every day a member logs, corrects or completes flows through the event pipeline into the Insight
service's analytics without slowing down the member's request. When the same event arrives twice, or
two changes to the same day arrive in the wrong order, the analytics still end up describing the
member's entries exactly as they stand. An operator can follow one logged day from the request to the
analytics update, and an event that can never be processed ends up in the consumer's own
dead-letter queue.

**Why this priority**: Constitution Principle IV requires aggregation by an asynchronous, idempotent
consumer. Every figure in stories 1 and 2 depends on it, and a double-counted day would silently make
both wrong.

**Independent Test**: Deliver a member's events again, in a shuffled order and with repeats, and
check that every daily figure, every team bucket and every streak value is unchanged. Publish a
malformed event and check that it reaches the analytics consumer's dead-letter queue without retries,
and that the existing streak and challenge consumers still receive their events as before.

**Acceptance Scenarios**:

1. **Given** an `ActivityLogged`, `StreakUpdated` or `HabitCompleted` event, **When** it is published,
   **Then** the analytics consumer receives it, in addition to the consumers that already receive it.
2. **Given** an event that has already been processed, **When** it is delivered again, **Then** no
   figure changes.
3. **Given** changes to the same habit and day arriving in any order, **When** all have been
   processed, **Then** every figure is the one the member's entries, as they finally stand, describe.
4. **Given** a `StreakUpdated` that arrives before the `ActivityLogged` that caused it, **When** both
   have been processed, **Then** the streak figures are attributed to the right activity type, as if
   they had arrived in order.
5. **Given** an event that fails its envelope or schema check, **When** the consumer receives it,
   **Then** it goes to the consumer's own dead-letter queue at once, without retries, and nothing is
   written.
6. **Given** the analytics stores can't be reached, **When** an event arrives, **Then** it is retried
   and, if the outage outlasts the retries, dead-lettered. Members can still log days, because
   logging never waits for the consumer.

---

### User Story 4 - Members see how their team is doing (Priority: P3)

Below their own figures, a member's Analytics page shows "Your team": the team's completion-rate
trend for the same range and activity type, withheld exactly as in the manager's view. A member can
compare themselves with their team without learning anything about any one teammate.

**Why this priority**: The system design lets team members read their team's aggregates (sections 2
and 5), and it gives employees a reason to look at the team view the case study describes. Stories 1
and 2 deliver the slice's value without it.

**Independent Test**: As a member of the four-person team from story 2, open Analytics and check that
the team section shows the same figures and the same withheld buckets as the manager's view for the
same range and activity type.

**Acceptance Scenarios**:

1. **Given** a member whose team has buckets with 3 or more contributors in the range, **When** they
   open Analytics, **Then** the team section shows the team's figures for those buckets next to their
   own.
2. **Given** a team whose buckets are all withheld, **When** a member opens Analytics, **Then** the team
   section says there aren't enough contributors yet, and the member's own figures are unaffected.

---

### Edge Cases

- **Corrections:** changing a day from done to missed, or back, moves it between the counts. It never
  counts twice, and the completion rate follows (FR-005, FR-010).
- **Late logging:** days logged through slice 4's 7-day logging window update the figures of the day
  they belong to, not the day they were logged on. A team bucket may move from withheld to shown when
  a third member logs late.
- **Unlogged days:** a day the member didn't log is neither done nor missed (slice 4). It doesn't
  lower the completion rate; it ends a streak run, as in slice 5's streak rules.
- **Several habits of one type on one day:** each habit's entry counts in the done and missed counts.
  The member still counts once as a contributor to that day's team bucket for that type.
- **A habit's activity type:** fixed at creation (slice 4), so a habit's days never move between
  activity types.
- **Completed or archived habits:** their days can no longer change (slice 4). Days already counted
  stay counted. A completed habit counts once in the habits-completed figure.
- **A member who is also the manager of their own team:** their own days count in the team's
  aggregates like anyone else's. Their own analytics page shows only them, and Team view shows only
  aggregates.
- **A manager whose managed team changes:** the change takes effect at their next sign-in (slice 3);
  until then they keep reading the team their session names.
- **Deactivated members:** their days stay in their team's aggregates, so a team's history doesn't
  change when someone leaves. Nobody can read their individual analytics.
- **Team changes:** a member's team is fixed at registration (slice 3), so their days always count for
  the same team.
- **History from before this slice:** days, streaks and completions from before this slice was
  deployed aren't replayed, as in slices 5 and 6. Streak runs that started before it count from the
  first day the consumer saw.
- **Days older than a year:** analytics cover the last 365 days. Older figures may expire and can't be
  requested.
- **A streak event for a habit the consumer hasn't seen logged yet:** handled in any order (US3,
  scenario 4).
- **Malformed or unknown event:** dead-lettered at once, without retries, as in slices 5 and 6.
- **Analytics store unavailable:** reads return a "try again" response, and the app marks only the
  analytics area as unavailable.
- **Empty states:** a member with no logged days, a team with no contributors, and a range in which
  everything is withheld each say so in words, rather than showing empty or zero-filled charts.

## Requirements *(mandatory)*

### Functional Requirements

**Own analytics** (system design sections 2 and 5)

- **FR-001**: Every signed-in user MUST be able to read their own analytics for a date range and,
  optionally, one activity type. The service MUST identify the member only from their session, and
  MUST NOT offer any operation that takes another person's identifier.
- **FR-002**: For the range, the own analytics MUST give the done count, the missed count and the
  completion rate (done divided by done plus missed, with no value when both are zero), for all
  activity types together and per activity type.
- **FR-003**: The own analytics MUST also give a daily series over the range, with each day's done
  count, missed count and completion rate, for all activity types together and per activity type.
  Days with no entries MUST appear as days with no entries, not as zero completion.
- **FR-004**: Per activity type, the own analytics MUST give a daily streak trend, where each day's
  value is the longest run of consecutive done days ending on that day among the member's habits of
  that type, as slice 5's streak rules define a run. They MUST also give the longest run within the
  range and the member's best streak ever for that type, as reported by streak updates.
- **FR-005**: The own analytics MUST give the number of habits the member marked as completed in the
  range, per activity type.
- **FR-006**: A date range MUST be between 1 and 90 days long, MUST NOT end after the member's today
  and MUST NOT start more than 365 days before it. "Today" is the member's own calendar day, accepted
  with the one-day tolerance slices 4 to 6 use. Invalid ranges MUST be refused with a reason.

**Team aggregates** (constitution Principle I, system design section 5)

- **FR-007**: A team's aggregates MUST be readable by that team's members, by managers whose managed
  team it is, and by administrators, and by no one else. The service MUST enforce this on every
  request from the session's role, team and managed team, and a refused request MUST NOT reveal
  anything about the team.
- **FR-008**: A team's aggregates MUST be organized in buckets of one team, one calendar day and one
  activity type. Each bucket MUST give its number of distinct contributors (members with at least one
  done or missed entry of that type on that day), its done count, its missed count and its completion
  rate.
- **FR-009**: A team aggregate response MUST also give the totals for the range and the figures for
  all activity types together, subject to FR-014.
- **FR-010**: A bucket with fewer than 3 distinct contributors MUST be withheld: returned without any
  figure, including its contributor count, and marked as withheld, for every reader including the
  team's own members and administrators.
- **FR-011**: The minimum group size and the withholding decision MUST be defined in exactly one
  place in the Insight service, and every team figure the service returns MUST pass through it. It
  MUST be covered by unit tests at the threshold (2 and 3 contributors) and for combined figures.
- **FR-012**: A team aggregate response MUST NOT contain a member identifier, name or per-member figure.
  The service MUST NOT offer any operation that lists who contributed to a team or bucket.
- **FR-013**: Team aggregates MUST count the days of every member of the team, including managers and
  administrators who belong to it and members who were deactivated later.
- **FR-014**: Combined figures (all activity types together, totals over a range) MUST NOT let a
  reader recover a withheld bucket by subtracting shown figures from one another, across activity
  types or across overlapping date ranges. Every combined figure MUST therefore be built only from
  buckets that are themselves shown: a withheld bucket MUST NOT contribute to any figure a reader
  sees. A combined figure's contributor count MUST be the distinct contributors across the shown
  buckets it is built from. A combined figure built from no shown bucket MUST be withheld like a
  bucket.

**Aggregation** (constitution Principle IV)

- **FR-015**: Own analytics and team aggregates MUST be computed by an asynchronous consumer of
  `ActivityLogged`, `StreakUpdated` and `HabitCompleted`, never in the member's request to log a day
  or complete a habit. The consumer MUST publish no events.
- **FR-016**: The result MUST be the same whatever order events arrive in and however often each is
  delivered. When two changes to the same habit and day disagree, the one that happened later MUST
  win, as in slices 5 and 6. A redelivered event MUST change nothing.
- **FR-017**: The consumer MUST use slice 5's shared consumer foundations: envelope and schema checks,
  repeat detection recorded in the same all-or-nothing step as the state change, dead-lettering into
  its own dead-letter queue, structured logging and trace propagation.
- **FR-018**: The consumer MUST belong to the Insight service's boundary and use only the Insight
  service's own high-throughput stores (Principle II, D9). It MUST NOT read another service's store
  or call any service.
- **FR-019**: The routing rules MUST add delivery of `ActivityLogged`, `StreakUpdated` and
  `HabitCompleted` to the analytics consumer, in the single routing definition from slice 5. The
  existing deliveries to the streak and challenge consumers MUST be unchanged.
- **FR-020**: Locally, this slice MUST NOT change how the event dispatcher delivers, retries,
  dead-letters or schedules events, because slice 8 changes that code in parallel. Its local changes
  are limited to the routing rules, registering the new consumer and its dead-letter queue, and the
  new tables in the local table definitions.

**Reads and availability**

- **FR-021**: Own analytics and team aggregates MUST answer from the Insight service's own stores. If
  a store can't be reached, the read MUST return a "try again" response.
- **FR-022**: The Insight service MUST keep at least the last 365 days of analytics. Older data MAY
  expire.

**Web app** (system design section 8)

- **FR-023**: The app MUST offer an analytics page for every signed-in user, showing their own
  figures (FR-002 to FR-005) and, below them, their team's aggregates for the same range and activity
  type (FR-008 to FR-010).
- **FR-024**: The app MUST offer a team view for managers and administrators. A manager sees their
  managed team. An administrator chooses any team from the team list. Navigation to it MUST be shown
  to managers and administrators only, and navigation to Analytics to every role. The navigation is a
  convenience: access is enforced by the service (FR-007).
- **FR-025**: Both pages MUST offer an activity type filter (all, or one of the platform's activity
  types) and a date range filter with quick choices (last 7, 30 and 90 days) and custom dates within
  FR-006. They MUST react to each change without a reload and keep the filters, and on the team view
  the chosen team, in the page address.
- **FR-026**: Withheld buckets MUST be shown as gaps marked "not enough contributors", never as zero,
  and every page with withheld data MUST say why data is withheld.
- **FR-027**: The trend chart MUST be a component in the shared component library and use its design
  tokens, including any new ones for series and withheld gaps, defined once in the library
  (constitution, platform constraints). It MUST offer a text alternative listing the values, so the
  figures are available without seeing the chart.
- **FR-028**: The app MUST NOT compute analytics, aggregates or withholding itself. It MUST show only
  what the service returns.
- **FR-029**: If analytics can't be loaded, the app MUST show the rest of the page normally and mark
  only the affected area as temporarily unavailable.

**Contracts, privacy and operations**

- **FR-030**: The Insight service's operations MUST be committed to the repository's contracts before
  or alongside their implementation. Contract tests MUST check every operation against them. Any
  change the consumer needs in an existing event schema MUST be additive and made in the contract
  first.
- **FR-031**: Authorization tests MUST prove that no member, manager or administrator can read another
  person's analytics through any operation; that managers and employees are refused every team but
  the ones FR-007 allows them; and that no team response reveals a figure for a bucket below the
  minimum group size or one recoverable by FR-014's subtraction.
- **FR-032**: Logs, metrics, traces, dead-lettered events and error messages MUST identify people,
  habits and teams only by opaque identifiers, and MUST NOT contain per-person analytics figures.
- **FR-033**: The consumer's logs and traces MUST carry the correlation identifier and trace context
  of the event that caused them, so an operator can follow one logged day from the request to the
  analytics update.
- **FR-034**: The slice MUST run end to end on the local platform with one start command. Automated
  local checks MUST prove that a logged day appears in the member's own analytics and, once three
  members contributed, in their team's aggregates; that a bucket with fewer contributors is withheld;
  that a manager can't read an individual's analytics; and that no habit name or session token
  reaches the logs or events. A separate load check MUST measure SC-001, SC-002 and SC-008 with
  members logging at once. The README MUST describe analytics and the team view and the walkthrough
  steps for them.

### Key Entities

- **Member day (per activity type):** one member's done count, missed count and number of
  completed habits for one calendar day and one activity type. Readable only by that member. Owned
  by the Insight service in its own high-throughput store.
- **Habit runs:** the consumer's record of one member's habit: its activity type, its runs of
  consecutive done days, its best streak as reported by streak updates, and whether it was
  completed. The streak trend and best streak per activity type are read from it. Readable only by
  that member.
- **Day status (consumer's copy):** the consumer's record of whether a member's habit was done or
  missed on a day, and the time of the change, so figures can be recomputed in any event order.
  Never returned by any read.
- **Team bucket:** one team's distinct contributors, done count and missed count for one calendar
  day and one activity type. The only form in which anyone but the member sees figures built from a
  member's days. Withheld below 3 contributors.
- **Suppression policy:** the single rule that decides whether a team figure may be shown (minimum
  group size 3, FR-011, FR-014).

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: After a member logs a day, their own analytics include it within 5 seconds in 95% of
  cases on the local platform, with up to 10 members logging at once.
- **SC-002**: After the third member of a team logs a day of one activity type, the team's bucket for
  that day and type is shown within 5 seconds in 95% of cases on the local platform.
- **SC-003**: In the automated tests, for at least 100 shuffled orderings with repeated events, every
  member day, every streak trend value and every team bucket equals the one computed directly from the
  final entries. That holds in 100% of runs.
- **SC-004**: Delivering every event of a test run a second time changes zero figures.
- **SC-005**: For every member and range in the automated tests, the own analytics' done and missed
  counts equal the member's activity history for the same range and activity type, in 100% of cases.
- **SC-006**: 100% of attempts in the automated authorization tests to read another person's
  analytics, or a team the caller may not read, are refused, for every role.
- **SC-007**: Across the automated tests and a walkthrough run, zero team responses show any figure
  for a bucket with fewer than 3 contributors, and zero withheld buckets can be recovered from the
  figures shown.
- **SC-008**: A 90-day view, for one activity type or all of them, loads within 1 second in 95% of
  cases on the local platform, and the visible view follows each filter change within 1 second.
- **SC-009**: A search of every event, dead-lettered event and log entry produced by the full test
  suite and a walkthrough run finds zero habit names, session tokens or per-person analytics figures.
- **SC-010**: An evaluator following the README on a fresh local installation, in under 10 minutes:
  logs days as three members of one team, opens their own analytics as one of them, and opens the
  team view as that team's manager and sees the team's figures with no individual's.

## Assumptions

- **Completion rate counts logged days only:** slice 4 records "missed" only when the member says so,
  and leaves unlogged days unlogged. The rate is therefore done divided by done plus missed. Measuring
  against every day of every active habit would need habit lifecycles the consumer doesn't receive,
  and would turn every forgotten day into a miss.
- **Daily buckets per activity type:** the team trend is shown per calendar day, per activity type and
  for all types together, matching the member's own view. The bucket's calendar day is the member's
  day from the event, so members in different time zones count on their own days. Because combined
  figures use only shown buckets (FR-014), a small team whose members log different activity types
  may show little or nothing; that is the intended price of privacy.
- **Contributors are members who logged:** a member contributes to a bucket when they logged at least
  one entry, done or missed, of that type on that day. Members who logged nothing on a day don't
  count toward its minimum group size.
- **Team members see their team's aggregates:** the system design gives team members, the team's
  manager and administrators read access to team aggregates (section 5), so the employee's analytics
  page shows their team's figures too. The team view page itself is offered to managers and
  administrators, as the description asks.
- **Administrators look at one team at a time:** there is no cross-team or organization-wide
  aggregate in this slice, and no team ranking outside challenges (slice 6).
- **Streak trend is measured per habit, shown per activity type:** a run is consecutive done days of
  one habit, as Tracking's streak rules define it. Per type, the trend shows the best of the member's
  habits of that type on each day. The best streak ever comes from the streak updates, so it can
  reach back before the range and before the consumer's own retained days. Streaks aren't aggregated
  per team in this slice.
- **Habits completed count on the day the completion happened:** `HabitCompleted` carries no
  calendar day, so a completion counts on the day it was recorded. Near midnight that can differ by
  a day from the member's own calendar. Completions are shown only in the member's own analytics:
  per day and per type they would almost never reach 3 contributors in a team.
- **Event contract changes, if any, are additive:** if the consumer needs a field an existing event
  doesn't carry (for example the activity type on `StreakUpdated`), it is added as an optional field
  in the contract first and published by the event's owner, without breaking the streak or challenge
  consumers (FR-030).
- **Date ranges:** at most 90 days, within the last 365 days, judged on the member's calendar day.
  The default is the last 30 days ending today, for all activity types.
- **Data starts with this slice:** days, streaks and completions from before this slice was deployed
  aren't replayed, as in slices 5 and 6. A fresh local installation has none.
- **Past days in checks and demos are seeded on the bus:** as in slices 5 and 6, the automated checks
  publish valid `ActivityLogged` and `StreakUpdated` events for earlier days of members' own habits
  straight to the local bus, because slice 4's logging window allows no day before the day before a
  habit was created. At least one day per check goes through the Event Tracking service, so the full
  path from the member's request is covered.
- **Team names come from the Identity service's existing team list:** aggregates identify teams by
  identifier, and the app shows the names it already has from slice 3.
- **Slice 8 runs in parallel:** slice 8 adds the notification queue target and the scheduled
  `ReminderDue` to the event dispatcher. This slice adds only routing rules, the registration of its
  consumer and its dead-letter queue, so the two branches meet only in the routing definition, the
  local queue definitions and the consumer registration, where both add entries.
- **Dependencies:** this slice relies on slice 2's component library, app shell and local platform,
  slice 3's sessions, roles, teams and managed teams, slice 4's habits, activity types, logging window
  and activity history, slice 5's routing, shared consumer foundations, dead-letter handling and
  streak rules, and slice 6's shared high-throughput store plumbing for .NET services.
