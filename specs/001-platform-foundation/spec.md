# Feature Specification: Platform Foundation

**Feature Branch**: `001-platform-foundation`

**Created**: 2026-11-23

**Status**: Draft

**Input**: User description: "Foundation slice (slice 2 in section 11 of
docs/architecture/system-design.md): solution layout, the shared BuildingBlocks library and a
template service; the local infrastructure (relational database, NoSQL store, queue,
event-dispatcher skeleton, gateway, and a telemetry collector with trace, log and dashboard
viewers); the SvelteKit app shell and the Stencil component library with design tokens."

This slice adds no wellness features. It builds the platform that every later slice
(Identity through cloud deployment) runs on, and the local environment that graders use to run
the submission. Technology choices are already fixed by the constitution and the system design
(sections 7, 8, 9.1 and 10), so this spec does not repeat them.

**Actors:**
- **Evaluator:** a grader who runs the submission locally.
- **Developer:** a person building the later slices.
- **Operator:** a person diagnosing a request that went wrong.

## Clarifications

### Session 2026-11-24

- Q: Which repository layout should TeamPulse follow? → A: Self-contained service folders.
  Each service folder holds its API project, test project and image definition. The top-level
  layout from system design section 10 stays, and these single, shared files are added at the
  root:
  - the solution file
  - shared build settings
  - central package versions
  - the SDK version pin
  - the npm workspaces definition
  - the editor settings
  - the CI folder
- Q: How should the services and the in-VPC Lambda reach cloud provider APIs, given that a
  managed NAT Gateway costs about $1.20/day? → A: Public subnets with the Internet Gateway.
  - The deployed assignment gives the application tier a direct internet route and public
    addresses.
  - The architecture still shows the NAT Gateway, labelled as the production target.
  - This slice is unaffected, because it only runs locally.
  - The next answer superseded the "in-VPC Lambda" part of this question: no Lambda runs in
    the VPC (D14).
- Q: With the services in public subnets, how should the challenge-processor Lambda get
  challenge rules and enrollments? → A: From its own enrollment projection in the NoSQL store.
  - The projection is built from `ChallengeJoined` events, which now carry the challenge's
    activity type, dates and target.
  - No Lambda runs inside the VPC.
  - This takes effect in slice 6 and doesn't change this slice.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Start the whole platform with one command (Priority: P1)

An evaluator clones the repository onto a machine where only a container runtime is
installed and runs one start command. They get the full local platform:
- the web app shell at one local address
- all six service skeletons
- a local stand-in for every managed cloud dependency

They don't need a cloud account, don't create any secrets by hand, and don't install any other
tools.

**Why this priority**: Local setup is a graded deliverable (constitution Principle V). Every
later slice is built, tested and demonstrated on this environment, so nothing else can start
until it works.

**Independent Test**: On a clean checkout, run the start command. Check that every component
reports healthy and that the app shell loads at the documented address.

**Acceptance Scenarios**:

1. **Given** a clean checkout with no local secrets, **When** the evaluator runs the start
   command, **Then** local secrets are generated on that machine, every component starts, and
   every component reports healthy, either through its own health check or through the smoke
   check for components whose images can't run one.
2. **Given** the platform is running, **When** the evaluator opens the documented local
   address, **Then** the TeamPulse app shell loads.
3. **Given** the platform has run before, **When** it is stopped and started again, **Then**
   it reuses the secrets generated earlier and keeps its stored data.
4. **Given** the evaluator wants a fresh state, **When** they run the documented reset step,
   **Then** all local data and generated secrets are removed, and the next start behaves like
   a first start.
5. **Given** a newcomer reading the README, **When** they follow its setup section, **Then**
   they can start, stop and reset the platform and find every local address (the app and the
   telemetry viewer) without other help.
6. **Given** the platform is running, **When** another machine on the same network tries to
   connect to any port the platform publishes, **Then** the connection is refused.
7. **Given** the database credentials generated for one service, **When** they are used to
   open another service's database, **Then** access is denied.

---

### User Story 2 - Every service gets the same secure, observable behaviour (Priority: P2)

A developer working on any of the six services gets all of the following from one shared
library, with no copy of that code in any service:
- authentication and role-based authorization
- a standard error format
- correlation IDs
- structured logging and tracing
- a health check
- a published API description

**Why this priority**: Principles VI and VII apply to every service. Doing the work once keeps
the six services consistent, and it lets the later slices focus on domain behaviour.

**Independent Test**: Automated tests against the shared library and each service skeleton
prove token rejection and acceptance, the error format, correlation and health. No other
slice is needed.

**Acceptance Scenarios**:

1. **Given** a request with a missing, expired, tampered, wrong-issuer, wrong-audience or
   unexpected-algorithm token, **When** it reaches a protected endpoint, **Then** it is
   rejected as unauthenticated in the standard error format, and one authentication-failure
   log event is recorded without the token.
2. **Given** a valid token whose role the endpoint's policy doesn't allow, **When** the request
   arrives, **Then** it is rejected as forbidden in the standard error format.
3. **Given** a valid token with an allowed role, **When** the request arrives, **Then** it
   proceeds, and the endpoint can read the caller's user ID, role, team and managed team.
4. **Given** an endpoint the developer didn't explicitly mark as public, **When** it is called
   without a token, **Then** it is rejected. Endpoints are protected by default.
5. **Given** an unhandled error inside a service, **When** the caller gets the response,
   **Then** the response uses the standard error format, includes the correlation ID and
   reveals no internal details. The full error is logged.
6. **Given** a service started without a required setting, **When** it starts, **Then** it
   refuses to run and logs the missing setting's name but not any value.
7. **Given** a running service, **When** its health check and API description are requested,
   **Then** both answer without a token, and the API description matches the service's
   committed contract.
8. **Given** the build output of any service, **When** it is inspected, **Then** it contains
   no secrets and no environment-specific settings, so the same output can run locally and in
   the cloud.

---

### User Story 3 - Follow one request through the system (Priority: P3)

An operator takes the correlation ID from any response. In one local viewer, they find every
log entry and the full trace for that request, from the gateway to the service.

**Why this priority**: The cloud deployment is judged partly on observability (Principle VII).
Correlation has to be built in from the first service, because adding it later means touching
every service again.

**Independent Test**: Send a request through the gateway, copy the correlation ID from the
response, and find the matching log entries and trace in the viewer.

**Acceptance Scenarios**:

1. **Given** any request through the gateway, **When** the response returns, **Then** it
   carries a correlation ID.
2. **Given** a caller sends a well-formed correlation ID, **When** the request is handled,
   **Then** that ID is kept. A malformed or overlong ID is replaced with a new one.
3. **Given** a correlation ID, **When** the operator searches the viewer for it, **Then** they
   see the request's log entries from every component it passed through. From any of those
   entries they can open the matching trace.
4. **Given** the telemetry components are stopped, **When** requests continue to arrive,
   **Then** the services keep serving them.

---

### User Story 4 - Shared look and feel from one component library (Priority: P4)

A UI developer defines the visual design values (colour, typography, spacing, corner radius
and elevation) once, in the component library. Both the library's components and the app shell
use them. The app shell builds to static files that the gateway serves.

**Why this priority**: The case study calls for central governance of design tokens. Setting
up the token pipeline before any screen exists stops values from being duplicated later.

**Independent Test**: Change one token value, rebuild, and check that the app shell and a
library component both show the change. Then open and refresh an app path directly.

**Acceptance Scenarios**:

1. **Given** a token value is changed in the library, **When** the library and the app are
   rebuilt, **Then** both show the new value and no other file needed editing.
2. **Given** the app shell, **When** it is built, **Then** the output is static files only and
   is served with no server-side runtime.
3. **Given** a user opens or refreshes any app path directly, **When** the page loads, **Then**
   the app starts and shows the right page. An unknown path shows the app's not-found page.
4. **Given** the component library, **When** a developer opens its preview, **Then** they can
   view each component with sample inputs. In this slice that is the progress ring, and it
   exposes its value to assistive technology.
5. **Given** any page of the app shell, **When** it loads, **Then** the library's components
   can be used on that page.

---

### User Story 5 - The local event bus accepts events in the cloud format (Priority: P5)

A developer publishes events to the local event-bus stand-in using the same publish request
the cloud event bus accepts. The stand-in validates each event, matches it against the shared
routing rules and records the outcome. Delivery to consumers arrives with the event pipeline
slice (slice 5).

**Why this priority**: The publishers arrive in slice 4 and the consumers in slice 5. A
skeleton here proves that the stand-in starts with the rest of the platform and speaks the cloud
format, but nothing depends on it yet.

**Independent Test**: Send a batch that mixes well-formed and malformed events to the
stand-in. Check the per-event results and the logged routing outcomes.

**Acceptance Scenarios**:

1. **Given** a batch of up to 10 well-formed events, **When** it is published, **Then** each
   event is accepted and assigned an event ID.
2. **Given** a batch that contains some malformed entries, **When** it is published, **Then**
   each malformed entry is rejected with a reason, and the well-formed entries are accepted.
3. **Given** routing rules in the shared routing file, **When** an event is accepted, **Then**
   it is matched on its source and event type only. The outcome (the matched rule names, or
   "unrouted") is logged with envelope metadata only, never the payload.
4. **Given** an invalid routing file, **When** the stand-in starts, **Then** it refuses to run
   and reports what is wrong with the file.

---

### Edge Cases

- **Gateway port in use:** if the host port is already taken, the start fails with a message
  that names the port. The port can be changed through configuration without editing code.
- **One service fails to start:** the other components keep running. Requests to that
  service's path prefix get a "service unavailable" response in the standard error format.
- **Unowned API path:** a request to an API path that no service owns gets a not-found
  response in the standard error format.
- **Clock tolerance:** a token is still accepted up to 60 seconds past its expiry, to allow for
  clock differences, and rejected after that.
- **Missing claim:** a token without a required claim, such as role or team, is rejected as
  unauthenticated.
- **Algorithm confusion:** a token signed with no algorithm, or with a symmetric algorithm, is
  rejected even if its claims are valid.
- **Interrupted first start:** if the first start stops partway through generating secrets,
  the next start doesn't leave the databases and services with mismatched credentials.
  Secret generation is all-or-nothing.
- **Host operating systems:** the platform starts on Windows, macOS and Linux hosts, and the
  host's line-ending settings don't break any startup step.

## Requirements *(mandatory)*

### Functional Requirements

**Local environment**

- **FR-001**: The whole platform MUST start from a clean checkout with a single start command.
  The only prerequisite is a container runtime with multi-container support. No cloud account
  is needed.
- **FR-002**: The local environment MUST start all of the following:
  - The six services: Identity, Habit, Event Tracking, Challenge, Insight and Notification.
  - A local stand-in for each managed cloud dependency in system design section 9.1:
    - a relational database
    - a NoSQL key-value store
    - a message queue
    - an event bus, as a skeleton in this slice
    - a gateway that also hosts the static files
    - locally generated, uncommitted secret files in place of the secret store
    - a telemetry pipeline with log, trace and dashboard viewing
- **FR-003**: The relational stand-in MUST give each service that owns relational data
  (Identity, Habit, Event Tracking and Challenge) its own database and its own credentials. One
  service's credentials MUST NOT be able to access another service's database.
- **FR-004**: The local environment MUST generate any missing local secrets on the machine on
  first start and reuse them on later starts.
  - No secret may be committed to the repository.
  - A committed example settings file MUST name every setting. Secret settings MUST have
    placeholder values only; non-secret settings MAY show their defaults.
- **FR-005**: Every component MUST report its health, either through its own health check or,
  when its image can't run one, through the automated smoke check. A component that needs
  another at startup MUST NOT start until that dependency is healthy.
- **FR-006**: Only the gateway and the telemetry viewer need to be reachable from the host.
  Every port published to the host MUST accept connections from the local machine only.
- **FR-007**: The data in the relational store, the NoSQL store and the log store, plus the
  generated secrets, MUST survive a stop and restart. Traces and queue contents may be lost on
  restart in this slice. A documented reset step MUST remove all local data and generated
  secrets.
- **FR-008**: The README MUST cover:
  - the prerequisites
  - how to start, stop and reset
  - every local address
  - troubleshooting for the common failures: port in use, and container runtime not running

**Gateway**

- **FR-009**: One local entry point MUST serve the web app at the root path. It MUST forward
  each service's API path prefix to that service, matching the cloud routing table in system
  design section 4.1. This applies to Identity, Habit, Event Tracking, Challenge and Insight.
  Notification has no public route.
- **FR-010**: An API path that no service owns MUST return not-found in the standard error
  format. Any other path MUST return the web app, which handles routing in the browser.
- **FR-011**: When a service is unavailable, requests to its prefix MUST return a
  service-unavailable response in the standard error format. Other prefixes MUST be unaffected.

**Shared service behaviour** (provided once, by the shared library, to every service)

- **FR-012**: Every endpoint not explicitly marked public MUST require a valid access token.
  Validation MUST check:
  - the signature, against the configured public key
  - the issuer and the audience
  - the expiry, with at most 60 seconds of clock tolerance
  - that the signing algorithm is the single allowed asymmetric algorithm
  - that all required claims are present
- **FR-013**: Endpoints MUST be able to require the `employee`, `manager` or `admin` role. They
  MUST be able to read the caller's user ID, role, team and (for managers) managed team.
- **FR-014**: Every authentication failure MUST produce exactly one distinct, countable log
  event, so that a cloud alarm can count failures. The event MUST include a reason category
  and the correlation ID, and MUST NOT include the token.
- **FR-015**: Every error response MUST use one standard, machine-readable format containing
  the problem type, title, status and correlation ID. Error responses MUST NOT contain stack
  traces or internal details.
- **FR-016**: Correlation IDs and trace context MUST be handled as follows:
  - Each service MUST accept a well-formed incoming correlation ID, or generate one.
  - It MUST return the correlation ID on every response, pass it on outgoing calls, and
    include it in every log entry.
  - Trace context in the W3C Trace Context format MUST be propagated the same way.
- **FR-017**: Services MUST write structured logs to standard output, one entry per line. Each
  entry MUST include the timestamp, level and service name. Entries written while handling a
  request MUST also include the correlation ID, and entries written inside a trace MUST
  include the trace ID. Entries MUST NOT contain any of the following:
  - credentials, tokens or secrets
  - request or response bodies
  - wellness details (Principle I)
- **FR-018**: When telemetry export is configured, services MUST send logs and traces to the
  telemetry pipeline. If the pipeline can't be reached, the service MUST keep serving requests.
- **FR-019**: Each service MUST expose a health check that needs no token and reports whether
  the service process is running, regardless of whether downstream dependencies are available.
- **FR-020**: Each service with a public route MUST publish its API description. The published
  description MUST match the service's contract in the shared contracts location, and an
  automated contract test MUST verify this.
- **FR-021**: All configuration MUST come from the environment. If a required setting is
  missing or invalid, the service MUST refuse to start and name the setting, never its value.
- **FR-022**: Each service MUST serve its endpoints under its own public path prefix, so the
  same paths work locally and in the cloud without the gateway rewriting them.
- **FR-023**: The shared library MUST contain cross-cutting behaviour only. It MUST NOT contain
  domain types, shared entities or shared business request and response models. Generic
  contract primitives that carry no business data (the event envelope and the paged-list shape)
  are allowed (system design section 7, D17).

**Service skeletons**

- **FR-024**: Each of the six services MUST exist as its own independently buildable and
  deployable unit.
  - Its code, tests and image definition MUST live together in one folder, following the
    repository layout in system design section 10.
  - Each MUST follow the same skeleton shape, be wired to the shared behaviour, and have no
    domain endpoints yet.
- **FR-038**: Build settings, dependency versions and toolchain versions MUST each be defined
  once for the whole repository, not repeated per service or per package.
- **FR-025**: Each service's build output MUST run unchanged both locally and in the cloud.
  Only configuration may differ.

**Contracts**

- **FR-026**: The shared contracts location MUST contain:
  - an API contract for each service with a public route, with no business operations yet.
    The health check and the API description itself sit outside the contract.
  - the event envelope schema, whose fields are the event ID, schema version, occurrence time,
    correlation ID, trace context and data
  - the routing rules file, with no rules yet

**Event bus stand-in**

- **FR-027**: The event bus stand-in MUST accept publish requests in the cloud event bus's
  format, with up to 10 events per request, and MUST return a result for each event.
- **FR-028**: The stand-in MUST load the routing rules from the shared routing file at
  startup. It MUST match events on source and event type only, and MUST refuse to start if the
  file is invalid.
- **FR-029**: The stand-in MUST log the routing outcome of each event using only envelope
  metadata. In this slice it MUST NOT deliver events to consumers.

**Web app shell and component library**

- **FR-030**: The app shell MUST provide a layout with a header, a navigation area and a
  content region, plus a landing page and a not-found page. It MUST build to static files only.
- **FR-031**: Design tokens MUST be defined once, in the component library, covering colour,
  typography, spacing, corner radius and elevation. Both the library's components and the app
  MUST use these tokens. The app's styles MUST NOT repeat literal values that a token covers.
- **FR-032**: In this slice the component library MUST deliver a progress ring. It takes a
  value from 0 to 100 and a label, and exposes both to assistive technology.
- **FR-033**: The component library MUST provide a preview that developers can open locally to
  view each component with sample inputs.
- **FR-034**: Every text colour token MUST reach at least a 4.5:1 contrast ratio against the
  background tokens it is meant to be used on (WCAG 2.1 AA).

**Quality**

- **FR-035**: Each part of the slice MUST have automated tests that run without the full
  environment. The parts are the shared library, the service skeletons, the event bus
  stand-in, the app shell and the component library.
- **FR-036**: The shared library's automated tests MUST cover every rejection case in FR-012
  and every role policy in FR-013.
- **FR-037**: An automated smoke check MUST run against the started environment. It MUST
  confirm that every component is healthy and that each public service's API description can
  be reached through the gateway.

### Key Entities

- **Access token claims:** what every service reads from a validated token:
  - user ID
  - role (`employee`, `manager` or `admin`)
  - team
  - managed team (managers only)
  - issuer, audience and expiry

  The Identity slice issues tokens. This slice only validates them.
- **Correlation context:** the correlation ID and trace context of one request. They are
  carried across components and recorded in every log entry and trace.
- **Standard error:** the one error shape every service returns, with the problem type, title,
  status and correlation ID.
- **Event envelope:** the wrapper around every event's data:
  - event ID
  - schema version
  - occurrence time
  - correlation ID
  - trace context

  The data inside it never contains free text (Principle I).
- **Routing rule:** a named rule that matches events on source and event type, and lists the
  targets that receive them. It is shared by the local stand-in and the cloud deployment.
- **Design token:** a named visual design value in one of these categories: colour,
  typography, spacing, corner radius or elevation. It is defined once and used everywhere.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A newcomer whose machine has only a container runtime can follow the README from
  a clean checkout to the app shell in a browser, using one start command:
  - the first start takes under 15 minutes, including first-time downloads on a 50 Mbit/s
    connection
  - later starts take under 3 minutes
- **SC-002**: After a start, 100% of components report healthy and the automated smoke check
  passes.
- **SC-003**: Given the correlation ID from any response, an operator can find all of that
  request's log entries and its trace in under 1 minute.
- **SC-004**: In automated tests, 100% of the token rejection cases are rejected and 100% of
  the valid-token cases are accepted. Each rejection produces exactly one
  authentication-failure log event.
- **SC-005**: Changing a cross-cutting behaviour (for example, the error format) means editing
  exactly one place, and all six services then show the change. The same holds for a design
  token: one edit, and both the app and the components show the change.
- **SC-006**: A secret scan of the repository's full history finds zero secrets.
- **SC-007**: The web app is served entirely as static files. Opening or refreshing any app
  path directly loads the app every time.
- **SC-008**: Stopping the telemetry components causes zero failed user requests.
- **SC-009**: Every text colour token meets the 4.5:1 contrast ratio against its intended
  background tokens.

## Assumptions

- **Technology:** the stack for each part (services, event consumers, gateway, stand-ins,
  telemetry viewers, app and component library) is fixed by the constitution and by system design
  sections 7–10. The plan records exact versions in CLAUDE.md.
- **"Template service":** this means the skeleton shape that all six services share, applied
  to every service in this slice. It is not a seventh running service, because Principle II
  allows exactly six. It is not a code generator either, because no further services will be
  added.
- **Deferred to the slices that first need them:**
  - The event outbox and publisher in the shared library move to slice 4 (Habits and activity
    logging), when the first two publishers arrive. This follows the rule in system design
    section 7 that code enters the library only once a second service needs it.
  - Each slice creates its own database tables, NoSQL tables and queues. This slice provides
    the stand-ins, plus each service's database and credentials.
  - The leaderboard table, progress card and trend chart components arrive with the slices
    that first display them.
  - Delivering events to consumers and the reminder schedule arrive in slices 5 and 8.
  - Queue persistence across restarts is decided in slice 8, when the first queue exists.
- **No login before Identity:** sign-in, role-based navigation and the feature routes arrive
  with Identity (slice 3) and later slices. Until then the app shell shows no role-specific
  content. Real tokens are issued only from slice 3, so this slice proves token validation
  with a key pair generated just for the tests.
- **Local tools:** the telemetry viewer and the component preview are for local use only, and
  they're reachable only from the local machine (FR-006), so they have no login. The trace
  viewer isn't deployed to the cloud (decision D8).
- **Cloud deployment:** deploying this slice to the cloud is out of scope (it belongs to
  slice 9). The slice MUST NOT prevent it: the same build outputs and configuration-only
  differences apply (FR-025).
  - The assignment deployment reaches cloud provider APIs through the Internet Gateway rather
    than a NAT Gateway (system design section 9.2).
  - Services therefore MUST NOT depend on being unreachable from the internet. They rely on
    accepting traffic only from the load balancer.
- **Machine resources:** the evaluator's container runtime has at least 4 GB of memory
  available.
- **Supported hosts:** Windows 11, macOS and Linux.

## Dependencies

- **Container runtime:** a container runtime with multi-container support. On the primary
  development machine this is Docker Engine 29.10 with the Compose plugin (`docker compose`), running inside WSL
  (Ubuntu-24.04).
- **Binding documents:** `docs/architecture/system-design.md` (Accepted v1.1) and the
  constitution (v1.3.0).
