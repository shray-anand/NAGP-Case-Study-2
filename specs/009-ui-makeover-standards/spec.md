# Feature Specification: UI Makeover and Frontend Code Standards

**Feature Branch**: `009-ui-makeover-standards`

**Created**: 2026-12-05

**Status**: Draft

**Input**: User description: "Slice 10: UI makeover and frontend code standards. Redesign the web
app and the Stencil library with a distinct visual identity (signature week ribbon, Pine / Glacier /
Ink / Marigold / Plum palette, one self-hosted typeface), move reusable UI into the library, and
restructure the frontend to a written standard: short files, constants, types and interfaces in
their own files, no hard-coded values, shared error and state handling, lint-enforced. No change to
behaviour, contracts, routes, roles or the privacy boundary. Keep the spec concise."

Slices 2 to 8 built every page the case study asks for. Each one works, but together they look like
a generic dashboard, and the code that serves them has grown unevenly: pages of 300 to 465 lines
that fetch, poll and render in one file, one error-mapping line copied 23 times, the same
loading-state type declared 7 times, and shared layout rebuilt page by page. This slice gives the
product a look of its own, built around its main daily task, and leaves the frontend in a shape a
new contributor can follow. It changes how things look and how the code is organised, not what the
product does.

**Actors:** Member (any signed-in user), Manager, Administrator, Evaluator (a grader following the
walkthrough) and Contributor (a developer working on the frontend).

## Clarifications

### Session 2026-12-05

- Q: On the dashboard, should the week ribbon replace today's separate Done / Missed buttons, or
  sit beside them? → A: It replaces them everywhere; selecting any day, today included, offers Done
  and Missed.
- Q: Do the file-length limits apply to test files and generated files? → A: No. Test files are
  exempt from the length limits but follow every other rule; generated files (API types, the
  library's component declarations) are exempt from all of them.
- Q: Where does a library component's user-facing text come from? → A: Through properties, with
  English defaults kept in the library's own messages file, never written inline in the component.
- Q: Do code-standard violations warn or fail? → A: They are errors: the lint step fails, with no
  warning-only rules and no blanket disables.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Member checks in from the week ribbon (Priority: P1)

A member opens the dashboard and sees each active habit with a week ribbon: the last 7 days, today
last. Each day shows its status (done, missed or not logged) and an unbroken run of done days reads
as one continuous band. Selecting a day, today included, offers Done and Missed for it; the
ribbon is the only logging control, replacing the separate today buttons. It appears on the
dashboard, the habit list and the habit page.

**Why this priority**: The daily check-in is the product's main job, and the ribbon is the one
element the new design is built around.

**Independent Test**: With three active habits, log today for each from the dashboard and confirm
the stored statuses, the band and the streak match what the previous design would have produced.

**Acceptance Scenarios**:

1. **Given** a habit with done entries for the last 3 days, **When** the member views it, **Then**
   those 3 days render as one band and the streak reads 3 days.
2. **Given** today is not logged, **When** the member selects today and chooses Done, **Then** the
   day shows done only after the service confirms it, and the band and streak update.
3. **Given** the service cannot be reached, **When** the member logs a day, **Then** the day keeps
   its previous status and a message says nothing was saved and offers to try again.
4. **Given** a habit created yesterday, **When** the member views its ribbon, **Then** days the
   logging window does not allow are shown as unavailable and cannot be selected.
5. **Given** a keyboard-only member, **When** they move through the ribbon, **Then** each day is
   reachable, announced with its date and status, and can be logged without a pointer.

---

### User Story 2 - Every page shares one visual identity (Priority: P1)

Every page, from sign-in to the administration pages, uses the same palette, typeface, type scale,
spacing and states. Loading, unavailable, empty and ready areas look and read the same everywhere.
Copy is plain and in sentence case; errors say what happened and what to do; empty areas invite the
next action.

**Why this priority**: A makeover that stops halfway reads as two products.

**Independent Test**: Visit every page as a member, a manager and an administrator, at desktop width
and at 360 px, and check each against the design rules in FR-001 to FR-008.

**Acceptance Scenarios**:

1. **Given** any page, **When** it renders, **Then** every colour, size, spacing, radius, shadow and
   duration it shows comes from the design tokens.
2. **Given** a section whose data failed to load, **When** it renders, **Then** it shows the shared
   unavailable state while the rest of the page keeps working.
3. **Given** a manager on the team view, **When** a figure is withheld for small group size,
   **Then** the withheld state is as clear as before and no individual figure appears anywhere.
4. **Given** a member who prefers reduced motion, **When** they log a day or join a challenge,
   **Then** the change is shown without animation.

---

### User Story 3 - Contributor works in a frontend built to a written standard (Priority: P1)

A contributor reads the frontend conventions in CLAUDE.md and finds the code follows them: short
route pages that only compose; data loading and watching in library modules; constants, types and
interfaces in their own files; no hard-coded values; one way to turn an error into a message; one
loading-state type. The lint step fails when a rule that can be checked is broken.

**Why this priority**: Without the standard, the redesign would be repainted on the same uneven
code, and the next change would undo it.

**Independent Test**: Run the lint step on the finished code (passes), then add a page with an
inline colour, a 200-line body and an inline type declaration, and confirm the lint step fails on
each.

**Acceptance Scenarios**:

1. **Given** the finished frontend, **When** the lint step runs, **Then** it passes with the new
   rules switched on.
2. **Given** a component with a literal colour, spacing or duration, **When** the lint step runs,
   **Then** it reports the line.
3. **Given** any route page, **When** a contributor opens it, **Then** it holds composition and
   page-specific layout only, with no fetching, polling, inline types or shared styles.

---

### User Story 4 - Contributor builds pages from library components (Priority: P2)

Reusable UI lives in the component library, with a preview entry for each piece: page header,
section with its four states, empty state, confirmation dialog, button, form field, form layout,
week ribbon, plus the existing badge, habit card, leaderboard, progress card, progress ring, status
badge, streak and trend chart. The app keeps only components specific to one route.

**Why this priority**: It makes the identity hold for future pages, but the pages can be redesigned
before every piece is extracted.

**Independent Test**: Open the library preview and confirm each component renders in every state;
search the app for a second copy of any of them and find none.

**Acceptance Scenarios**:

1. **Given** the library preview, **When** a contributor opens it, **Then** every component listed
   above has an entry showing each of its states.
2. **Given** an existing library component, **When** the app uses it, **Then** its tag,
   properties, events and slots are unchanged.

---

### User Story 5 - Evaluator sees the redesign in the walkthrough (Priority: P3)

The walkthrough documentation shows the redesigned pages, so a grader recognises what they see when
they run the app.

**Why this priority**: It is a deliverable, but it only records the work of the stories above.

**Independent Test**: Compare each screenshot in the docs with the running app.

**Acceptance Scenarios**:

1. **Given** the docs, **When** the evaluator follows the walkthrough (register, create a habit,
   log done and missed, view analytics), **Then** each step has a current screenshot.

### Edge Cases

- A long habit or challenge name at 360 px wraps or truncates with the full name still available;
  the ribbon never scrolls sideways.
- At 200% browser zoom every page remains usable without horizontal scrolling.
- An archived habit shows its ribbon read-only.
- A log rejected as a conflict shows the service's reason and reloads the habit, as today.
- The self-hosted font fails to load: text falls back to a system face without layout breaking.
- Status is never told by colour alone: each ribbon day and badge also differs by shape or text.
- Password managers still fill the sign-in and registration fields, and forms submit with Enter.
- A member with no habits, no challenges or no analytics yet sees an empty state that names the
  next action.

## Requirements *(mandatory)*

### Functional Requirements

#### Visual identity

- **FR-001**: The design tokens MUST stay defined once, in the component library, and MUST be the
  only source of colour, typeface, type scale, spacing, radius, elevation and motion values for the
  library and the app.
- **FR-002**: The token set MUST add the missing scales (spacing, radius, elevation, motion) and
  adopt the new palette, starting from Pine #1F5E4E (primary), Glacier #EEF3F6 (background), Ink
  #1E2A4A (text), Marigold #E8A33D (streaks only) and Plum #7A2E4F (missed). The plan MAY adjust
  values to meet FR-016.
- **FR-003**: The app MUST use one typeface, Schibsted Grotesk, served from the app's own files with
  a system fallback, with tabular numerals for streaks, counts and figures.
- **FR-004**: Type MUST follow one scale with body line length under 80 characters.
- **FR-005**: The design MUST NOT use all-caps labels, labels above every heading, identical card
  grids with one shared shadow, gradient washes or arrows appended to buttons. Hierarchy comes from
  spacing and type.
- **FR-006**: Motion MUST occur only in response to a user action (logging a day, joining a
  challenge), plus at most one page-load moment, and MUST be removed when the user prefers reduced
  motion.
- **FR-007**: Copy MUST be in sentence case and active voice. An action keeps one name throughout
  its flow. Errors MUST state what happened and what to do; empty states MUST name the next action.
- **FR-008**: Every page MUST be redesigned: sign-in, register, dashboard, habits (list, new,
  detail, team, history), challenges (list, detail, badges), analytics, manager view,
  administration (index, users, teams, challenges) and the error page.

#### Week ribbon

- **FR-009**: Each of the member's own habits MUST show a 7-day ribbon, today last, on the
  dashboard, the habit list and the habit page, matching the existing 7-day logging window.
- **FR-010**: Consecutive done days MUST render as one continuous band; missed and unlogged days
  MUST be distinguishable without colour.
- **FR-011**: Selecting an allowed day, today included, MUST offer Done and Missed; the ribbon
  replaces the separate today controls on every page. Days outside the logging window, and every
  day of an archived habit, MUST be shown but not selectable.
- **FR-012**: Logging from the ribbon MUST behave exactly as logging does today: the status changes
  only after the service confirms it, an unreachable service keeps the previous status and offers
  a retry, and a conflict shows the reason and reloads the habit.

#### Components

- **FR-013**: Every existing library component MUST be restyled to the new tokens with its tag,
  properties, events and slots unchanged.
- **FR-014**: The library MUST provide reusable components for the week ribbon, page header, section
  (loading, unavailable, empty and ready states), empty state, confirmation dialog, button, form
  field and form layout, each with tests and a preview entry. A component's user-facing text MUST
  be settable through properties, with English defaults in the library's own messages file.
- **FR-015**: The app MUST use the library components wherever they apply and MUST NOT keep its own
  copies of them.

#### Quality floor

- **FR-016**: Every text and graphic colour pair MUST meet WCAG 2.2 AA (4.5:1 text, 3:1 graphics
  and focus indicators), checked by the library's contrast tests extended to the new tokens.
- **FR-017**: Every page MUST be usable from 360 px wide and at 200% zoom, with a visible keyboard
  focus on every interactive element.
- **FR-018**: Sign-in and registration MUST keep working with browser autofill, password managers
  and the Enter key.

#### Code standards

- **FR-019**: CLAUDE.md MUST gain a "Svelte and Stencil conventions" section covering FR-020 to
  FR-026, and every rule that can be checked automatically MUST be enforced by the lint step as an
  error, with no warning-only rules and no blanket disables.
- **FR-020**: Route pages MUST only compose components and hold page-specific layout, within 150
  lines; every other frontend source file MUST stay within 200 lines and have one responsibility.
  Test files are exempt from the length limits only; generated files are exempt from FR-020 to
  FR-026.
- **FR-021**: Constants, types and interfaces MUST live in their own files per feature (in the app
  and the library), never declared inline in pages or components.
- **FR-022**: No hard-coded values: colours, sizes, spacing and durations come from tokens; API
  paths, limits, polling intervals, role names and status names from named constants; user-facing
  text from one central messages module.
- **FR-023**: Data loading, polling and watching MUST live in library modules or reactive classes,
  not in route pages.
- **FR-024**: One shared helper MUST turn an error into a message, and one shared type MUST describe
  an area's loading state; no copies remain.
- **FR-025**: Page style blocks MUST hold only page-specific layout; shared layout lives in one
  place.
- **FR-026**: Every module MUST start with a short comment saying what it is for and use explicit
  types; Svelte code MUST use runes only.

#### Boundaries

- **FR-027**: The slice MUST NOT change any backend service, API or event contract, route, role,
  navigation entry, smoke check or the privacy boundary.
- **FR-028**: Every existing app and library test MUST keep passing. A test MAY change only where
  markup changed, and MUST NOT lose any check of behaviour.
- **FR-029**: The docs MUST include a current light-mode screenshot of every page in FR-008, used
  by the walkthrough.

### Key Entities

- **Design token**: a named value (colour, type, spacing, radius, elevation, motion) with one role,
  defined once in the library.
- **Week ribbon day**: one of the last 7 days for one habit: date, status (done, missed, not
  logged), whether it may be logged, and whether it continues a band.
- **Area state**: the state of one independently loaded part of a page: loading, unavailable, empty
  or ready.
- **Message**: one user-facing text, identified by key, in the central messages module.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A member with three active habits logs today's status for all three from the dashboard
  in under 20 seconds, with at most two selections per habit.
- **SC-002**: 100% of colour pairs meet FR-016, and automated accessibility checks report no serious
  or critical issue on any page.
- **SC-003**: Every page renders without horizontal scrolling at 360 px and at 200% zoom.
- **SC-004**: The lint step reports zero violations: no route page over 150 lines, no other source
  file over 200, no colour, size, spacing or duration literal outside the token file, no inline
  type or constant declarations in pages or components.
- **SC-005**: Zero copies remain of the error-to-message mapping or the area-state type (from 23 and
  7 today), and zero app-side copies of any component in FR-014.
- **SC-006**: Every existing behaviour test passes, and the number of behaviour checks does not go
  down.
- **SC-007**: No page makes a request to a third-party host, and the added font files weigh at most
  100 KB compressed.
- **SC-008**: Every page in FR-008 has a current screenshot in the docs.

## Assumptions

- Light theme only; a dark theme is out of scope.
- The proposed palette is a starting point: the plan sets final values against FR-016 and records
  them in the token file.
- Schibsted Grotesk is used under its open font licence and ships with the library.
- User-facing text stays English; centralising it does not add translation support.
- The new library components' properties and events are defined in the plan's contracts.
- Existing behaviour (logging window, no optimistic updates, retries, withheld figures, role-based
  navigation) is unchanged; only its presentation changes.
- The frontend section of the system design (section 8) is updated if the plan finds the redesign
  changes anything it records.
- The Recommendation service and page remain out of scope.
