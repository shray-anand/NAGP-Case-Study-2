# Feature Specification: Identity

**Feature Branch**: `002-identity`

**Created**: 2026-11-26

**Status**: Draft

**Input**: User description: "Identity slice (slice 3 in section 11 of
docs/architecture/system-design.md): users, teams, roles, login and JWT issuing."

This slice makes TeamPulse usable by real people for the first time. People register into a
team, sign in, and get a session that every other service already knows how to check (slice 2
built the checking side). Administrators create teams and decide who is a manager or an
administrator. No wellness data is handled here: habits, activities, challenges and analytics
arrive in later slices.

The system design already fixes the session format, its lifetime, the role names and the
one-team-per-user model (sections 2 and 5, decision D5). This spec doesn't reopen them.

**Actors:**
- **Visitor:** a person who doesn't have an account yet, or isn't signed in.
- **Employee:** a signed-in user with the employee role.
- **Manager:** a signed-in user with the manager role. They belong to a team like everyone
  else, and are also assigned one team whose aggregates they may view.
- **Administrator:** a signed-in user with the admin role. They manage teams and user roles.
- **Evaluator:** a grader who runs the submission locally and follows the walkthrough.

## Clarifications

### Session 2026-11-26

- Q: Should repeated failed sign-ins block an email address outright, or only for the client
  that made them? → A: Count them per email address and client address together, so failures
  from one client never lock the account's owner out from another (FR-014).
- Q: How is cross-service acceptance of a session verified when no other service has a
  protected operation yet? → A: Through the shared session check that the four services with a
  public API use, with only the public key and Identity stopped. Notification has no public
  API. A call to a real protected operation of another service is first verified in slice 4
  (SC-004).

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Sign in and out (Priority: P1)

A person with an account opens TeamPulse, signs in with their email address and password, and
lands on the dashboard. The page shows who they are, their role and their team, and the
navigation shows only the areas their role uses. Their session lasts a fixed time. When it ends,
they are asked to sign in again and are returned to the page they were on. They can sign out at
any time.

On a fresh installation, the only account is the initial administrator, which is created
automatically on first start. This story is therefore testable before any other story exists.

**Why this priority**: Every later slice needs a signed-in user, and every other service
needs a session it can trust. The walkthrough and the demo recording both start with a sign-in.

**Independent Test**: On a fresh platform, sign in as the initial administrator with the
documented credentials. Check that the dashboard shows the administrator's identity, that the
session passes the shared session check every other service with a public API uses, and that
signing out returns to the sign-in page.

**Acceptance Scenarios**:

1. **Given** a fresh installation, **When** the evaluator follows the README, **Then** they
   find the initial administrator's email address and a documented way to read the password
   that was generated on their machine.
2. **Given** an active account, **When** its owner signs in with the correct email address and
   password, **Then** they get a session and land on the dashboard, which shows their display
   name, role and team.
3. **Given** a session issued by Identity, **When** it is checked by the shared session check
   that every service with a public API uses (Habit, Event Tracking, Challenge and Insight),
   **Then** it is accepted using only the public key, and the user's ID, role, team and, for a
   manager, managed team are available, without contacting the Identity service. Those
   services have no protected operations until slice 4, which adds the first end-to-end call.
4. **Given** a wrong password, an unknown email address or a deactivated account, **When**
   someone tries to sign in, **Then** they see the same generic message in each case, no
   session is issued, and an authentication-failure signal is recorded without the password or
   the email address.
5. **Given** a signed-in user whose session has expired, **When** they navigate or an operation
   is rejected as unauthenticated, **Then** they are sent to the sign-in page, and after
   signing in they return to the page they were on.
6. **Given** a signed-in user, **When** they sign out, **Then** the app forgets the session and
   shows the sign-in page, and the back button doesn't show protected pages again.
7. **Given** a visitor who isn't signed in, **When** they open any page other than sign-in or
   registration, **Then** they are sent to the sign-in page.
8. **Given** a signed-in user, **When** they look at the navigation, **Then** they see only the
   links for their role. The administration area is shown only to administrators.

---

### User Story 2 - Administrator sets up teams (Priority: P1)

An administrator opens the administration area and creates the teams that employees will join,
for example "Platform Engineering" or "Finance". They can see every team and how many active
members it has.

**Why this priority**: Every user belongs to exactly one team, chosen at registration, so
registration can't happen until teams exist. Team-shared habits, challenges and team analytics
in later slices are all organised by team.

**Independent Test**: Sign in as the initial administrator, create two teams, and check that
both appear in the team list and in the registration page's team choices. Check that an
employee's or manager's session is refused when it tries to create a team.

**Acceptance Scenarios**:

1. **Given** a signed-in administrator, **When** they create a team with a new name, **Then**
   the team appears in the administrator's team list with zero members, and in the team choices
   on the registration page.
2. **Given** an existing team, **When** an administrator tries to create another team with the
   same name, ignoring letter case and surrounding spaces, **Then** the request is rejected
   with a message that the name is taken.
3. **Given** a signed-in employee or manager, **When** they try to create a team through any
   route, including calling the service directly, **Then** the request is rejected as
   forbidden.
4. **Given** a fresh installation, **When** the administrator opens the team list, **Then** it
   already contains the initial team that the initial administrator belongs to.

---

### User Story 3 - Employee registers into a team (Priority: P1)

A new employee opens TeamPulse, chooses to register, and enters their email address, display
name and password, and picks their team from a list. After registering they are signed in
straight away and land on the dashboard as an employee of that team.

**Why this priority**: The submission walkthrough starts with "user registers". Without
self-registration, every account would have to be created by hand.

**Independent Test**: With at least one team created, register a new account through the app.
Check that the user is signed in as an employee of the chosen team, and that signing out and in
again with the same credentials works.

**Acceptance Scenarios**:

1. **Given** at least one team exists, **When** a visitor registers with a valid, unused email
   address, a display name, a password that meets the password rules and a team, **Then** an
   employee account is created in that team and the visitor is signed in.
2. **Given** an email address that already has an account, ignoring letter case and surrounding
   spaces, **When** someone registers with it, **Then** registration is rejected. The message
   doesn't reveal any detail of the existing account.
3. **Given** a password that breaks the password rules, **When** a visitor registers, **Then**
   registration is rejected with a message that states the rules, and nothing is stored.
4. **Given** a registration request that asks for a manager or administrator role, or for a
   team that doesn't exist, **When** it reaches the service, **Then** no elevated role is ever
   granted, and a request for a non-existent team is rejected.
5. **Given** no team exists yet besides the initial team, **When** a visitor opens the
   registration page, **Then** the initial team is the only choice.

---

### User Story 4 - Administrator assigns roles and managed teams (Priority: P2)

An administrator finds a user in the user list and changes their role. When making someone a
manager, the administrator also picks the one team whose aggregated trends that manager may
view. An administrator can also deactivate an account so it can no longer sign in, and
reactivate it later.

**Why this priority**: The privacy model depends on managers, and only an administrator can
create them. Slice 7 (insights and the manager view) needs at least one manager with a managed
team. Registration and sign-in still work without this story.

**Independent Test**: Register an employee, then as an administrator make them a manager of a
team. Sign in as that user and check that the session now carries the manager role and the
managed team. Check that a non-administrator can't change roles and can't list users.

**Acceptance Scenarios**:

1. **Given** a signed-in administrator, **When** they open the user list, **Then** they see
   every account's display name, email address, role, team, managed team and status, a page at
   a time, and can filter by team, role and status.
2. **Given** an employee, **When** an administrator makes them a manager and picks a managed
   team, **Then** the change is saved, and from the user's next sign-in their session carries
   the manager role and that managed team.
3. **Given** a request to make someone a manager without a managed team, or with a team that
   doesn't exist, **When** it reaches the service, **Then** it is rejected.
4. **Given** a manager, **When** an administrator changes them to employee or administrator,
   **Then** the managed team is cleared.
5. **Given** a role change, **When** the affected user still holds a session issued before the
   change, **Then** that session keeps its old role until it expires, and the next sign-in
   reflects the new role. The administration area states this delay.
6. **Given** an active account, **When** an administrator deactivates it, **Then** its owner
   can no longer sign in, and sees the same generic message as for a wrong password. When it is
   reactivated, sign-in works again.
7. **Given** only one active administrator, **When** anyone tries to demote or deactivate that
   administrator, **Then** the request is rejected, so the platform always keeps at least one
   active administrator.
8. **Given** a signed-in employee or manager, **When** they try to list users, change a role or
   deactivate an account through any route, **Then** the request is rejected as forbidden.

---

### User Story 5 - See my own account (Priority: P3)

Any signed-in user can see their own account: display name, email address, role, team and, for
a manager, managed team. They can't see anyone else's account.

**Why this priority**: The app needs the user's display name and team name, which the session
itself doesn't carry, to render the header and later the team widgets. It is small and builds on
Story 1.

**Independent Test**: Sign in as an employee and request your own account. Check that it
returns your details and that no operation available to an employee returns another person's
account details.

**Acceptance Scenarios**:

1. **Given** a signed-in user, **When** they request their own account, **Then** they get their
   display name, email address, role, team and managed team.
2. **Given** a signed-in employee or manager, **When** they try to read another user's account
   by any identifier, **Then** the request is rejected, and the response doesn't confirm
   whether that account exists.
3. **Given** any signed-in user, **When** they request the list of teams, **Then** they get
   each team's identifier and name only, so other screens can show team names next to team
   identifiers.

---

### Edge Cases

- **Email address formatting:** email addresses are compared ignoring letter case and
  surrounding spaces, so `Ana@Corp.com ` and `ana@corp.com` are the same account for
  registration and sign-in.
- **Repeated failed sign-ins:** after 5 failed attempts for one email address from one client
  address within 15 minutes, further attempts for that email address from that client address
  are refused for 15 minutes, with the same generic message. A correct password doesn't get
  through from that client during the window, but the account's owner can still sign in from
  any other client address.
- **Restart:** stopping and starting the platform doesn't recreate the initial administrator
  or reset its password. A full reset creates a new one with a new password.
- **Initial administrator already exists:** if an account with the configured initial
  administrator email address already exists at start-up, nothing is changed.
- **Self-demotion:** an administrator may demote or deactivate themselves only if another
  active administrator remains.
- **Manager of their own team:** a manager's managed team may be the team they belong to or a
  different one.
- **Two managers, one team:** more than one manager may be assigned the same managed team.
- **Deactivated user with a live session:** the session keeps working until it expires, at
  most 60 minutes. The administration area states this.
- **Tampered session:** a session altered to claim another role or team is rejected by every
  service (already covered by slice 2's checks, and re-verified with sessions issued by this
  slice).
- **Oversized or empty input:** display names, team names and passwords outside their length
  limits are rejected with a field-level message, never with a server error.
- **Sign-in page while signed in:** a signed-in user who opens the sign-in or registration page
  is sent to the dashboard.
- **Session signing key missing at start-up:** the Identity service refuses to start and logs
  which setting is missing, without any value.

## Requirements *(mandatory)*

### Functional Requirements

**Accounts and registration**

- **FR-001**: Visitors MUST be able to register with an email address, a display name, a
  password and a team chosen from the existing teams.
- **FR-002**: Self-registered accounts MUST always get the employee role. No input to
  registration may grant another role.
- **FR-003**: Email addresses MUST be unique across accounts, compared ignoring letter case and
  surrounding spaces, and MUST have a valid email format.
- **FR-004**: Passwords MUST be 12 to 128 characters long. No other composition rule applies.
- **FR-005**: Display names MUST be 1 to 100 characters after trimming. Team names MUST be 1 to
  60 characters after trimming.
- **FR-006**: Passwords MUST be stored only as a salted, slow one-way hash, and MUST never be
  returned, logged or included in an error.
- **FR-007**: After successful registration, the new user MUST be signed in without entering
  the password again.

**Sign-in and sessions**

- **FR-008**: Users MUST be able to sign in with their email address and password.
- **FR-009**: A successful sign-in MUST issue a signed session token that carries the user's
  ID, role, team and, for managers only, managed team, plus the issuer, the audience and an
  expiry 60 minutes after issue, as fixed by the system design (section 5).
- **FR-010**: Session tokens MUST be signed with a private key that only the Identity service
  can read. Other services MUST be able to verify them with the matching public key, which is
  distributed as non-secret configuration, without calling Identity.
- **FR-011**: There MUST be no session renewal. When a session expires, the user signs in again.
- **FR-012**: Sign-in MUST fail with the same message and response for an unknown email
  address, a wrong password, a deactivated account and a throttled attempt, and MUST
  take a similar time in each case, so the response doesn't reveal which accounts exist.
- **FR-013**: Every failed sign-in MUST record an authentication-failure signal that feeds the
  authentication-failure alarm, identified by an opaque value and never by the email address or
  password.
- **FR-014**: After 5 failed sign-in attempts for one email address from one client address
  within 15 minutes, the service MUST refuse sign-in for that email address from that client
  address for 15 minutes. Failures from one client address MUST NOT block sign-in for the same
  email address from any other client address, so nobody can lock another person out,
  including the initial administrator, whose email address is documented. The client address
  is the caller's address as seen at the platform's public entry point, not the address of an
  internal hop.
- **FR-015**: The sign-in response MUST tell the app when the session expires.

**Teams**

- **FR-016**: Administrators MUST be able to create teams. Team names MUST be unique, compared
  ignoring letter case and surrounding spaces.
- **FR-017**: The list of teams (identifier and name) MUST be readable without signing in, so the
  registration page can offer it, and by any signed-in user.
- **FR-018**: Administrators MUST be able to see each team's member count, which counts active
  accounts only. Other roles MUST NOT get member counts or member lists.

**User administration**

- **FR-019**: Administrators MUST be able to list accounts a page at a time, filtered by team,
  role and status. Each entry shows display name, email address, role, team, managed team and
  status.
- **FR-020**: Administrators MUST be able to change any account's role to employee, manager or
  admin. Making an account a manager MUST require an existing managed team. Any other role
  change MUST clear the managed team.
- **FR-021**: Administrators MUST be able to change a manager's managed team.
- **FR-022**: Administrators MUST be able to deactivate and reactivate accounts. A deactivated
  account MUST NOT be able to sign in.
- **FR-023**: The service MUST reject any change that would leave the platform with no active
  administrator.
- **FR-024**: Role, managed-team and status changes MUST take effect at the user's next sign-in.
  Sessions issued earlier keep their claims until they expire.
- **FR-025**: A user's team MUST stay the team chosen at registration. No operation in this
  slice changes it.

**Own account**

- **FR-026**: Any signed-in user MUST be able to read their own account: display name, email
  address, role, team, managed team.
- **FR-027**: Employees and managers MUST NOT be able to read any other account. Every
  operation that returns account details other than the caller's MUST be limited to
  administrators, and this MUST be enforced by the Identity service on every request.

**Initial administrator**

- **FR-028**: On first start, the platform MUST create one initial team and one initial
  administrator account in that team. The team name and the administrator's email address come
  from configuration, with documented defaults. The administrator's password MUST be generated
  per environment and MUST never be committed, built into an image or printed in logs.
- **FR-029**: The README MUST document the initial administrator's email address and the
  command that reads the generated password on a local installation.
- **FR-030**: Creating the initial team and administrator MUST be idempotent. A restart MUST NOT
  change an existing account or password.

**Web app**

- **FR-031**: The app MUST provide sign-in and registration pages, reachable without a session.
  Every other page MUST send a visitor without a valid session to sign-in, and return them to
  the original page after they sign in.
- **FR-032**: The app MUST show the signed-in user's display name, role and team in its header,
  and a sign-out control.
- **FR-033**: The navigation MUST show only the links for the user's role. This is a
  convenience. Access is enforced by the services (constitution Principle I).
- **FR-034**: The app MUST provide an administration area with the team list, team creation,
  the user list with its filters, role and managed-team changes, and deactivation and
  reactivation.
- **FR-035**: When any service rejects a request as unauthenticated, the app MUST treat the
  session as ended and send the user to sign-in.
- **FR-036**: Forms MUST show field-level validation messages, and MUST never show raw server
  errors.

**Contracts, privacy and operations**

- **FR-037**: Every Identity operation MUST be documented in the Identity service's published
  API contract before or alongside its implementation, and contract tests MUST verify that the
  implementation matches it.
- **FR-038**: Authorization tests MUST prove that employee and manager sessions are rejected by
  every administrator operation and by every operation that reads another user's account.
- **FR-039**: Logs, metrics and error messages from this slice MUST identify users only by
  opaque ID. They MUST NOT contain passwords, session tokens, password hashes or email
  addresses.
- **FR-040**: The Identity service MUST publish no events in this slice. Other services get the
  user's identity, role and team from the session.
- **FR-041**: The slice MUST run end to end under the local platform with one start command,
  and the README MUST describe sign-in, registration and the administration area.

### Key Entities

- **User account:** one person's access to TeamPulse. It has an opaque identifier, an email
  address (unique, compared ignoring case), a display name, a password credential (stored only
  as a one-way hash), exactly one role (employee, manager or admin), exactly one team, a
  managed team (managers only), a status (active or deactivated) and when it was created.
- **Team:** a group of users. It has an opaque identifier, a unique name and when it was
  created. Every user belongs to exactly one team. A manager is also assigned one managed team.
- **Session:** proof that a user signed in. It carries the user's identifier, role, team and
  managed team, the issuer, the audience and an expiry 60 minutes after issue. It is signed by
  Identity and checked by every service. It isn't stored.
- **Failed sign-in record:** the recent failed attempts for one email address from one client
  address, kept only long enough to apply the 15-minute throttle.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: A new employee can go from opening the registration page to seeing the dashboard
  in under 2 minutes, on the first attempt, with no help beyond the page itself.
- **SC-002**: An evaluator with a fresh installation can sign in as the initial administrator,
  create a team and make a registered user a manager of it in under 5 minutes by following the
  README.
- **SC-003**: 95% of sign-ins complete in under 2 seconds with 50 sign-ins running at once on
  the local platform.
- **SC-004**: A session issued by Identity passes the shared session check that each of the
  four other services with a public API (Habit, Event Tracking, Challenge and Insight) uses,
  using only the public key, while the Identity service is stopped. Notification has no public
  API and doesn't check sessions. A call to a real protected operation of another service is
  first verified in slice 4.
- **SC-005**: 100% of administrator operations and other-account reads are rejected for
  employee and manager sessions in the automated authorization tests.
- **SC-006**: Sign-in attempts with an unknown email address and with a wrong password are
  indistinguishable to the caller in message and response, and their median response times
  differ by less than 20%.
- **SC-007**: A search of all logs produced by the full test suite and a walkthrough run finds
  zero passwords, session tokens or email addresses.
- **SC-008**: Every failed sign-in in the automated tests produces exactly one
  authentication-failure signal.

## Assumptions

- **Sign-in method:** email address and password. Corporate single sign-on is out of scope; the
  case study only asks for "employee login and role-based access".
- **Registration is open:** anyone who can reach the app can register as an employee. A real
  internal deployment would sit behind the corporate network. The assignment's AWS deployment
  doesn't: it is public through CloudFront, so anyone with its URL can register. This is
  accepted because that deployment exists only for testing and the demo and is destroyed
  afterwards (D6). Restricting registration to email domains or invitations is out of scope.
- **Registration reveals that an email address is taken:** rejecting a duplicate registration
  tells the caller that an account exists for that address. Preventing this needs email
  confirmation, and there is no email delivery (D7). Sign-in still gives one generic message
  and similar timing for every failure (FR-012), which matters against password guessing.
- **Sign-in throttling per client address:** someone with many client addresses gets 5 guesses
  per address every 15 minutes. The 12-character password minimum (FR-004) keeps that
  impractical. Users who share one client address, such as an office network, can still
  throttle each other's sign-in for 15 minutes.
- **No password change or reset:** there is no email delivery (D7), so there is no reset link.
  Changing one's own password is also out of scope. Known limitation: a user who forgets their
  password can't recover that account in this slice.
- **No team moves, renames or deletion:** a user's team is fixed at registration (system design
  Q5), and teams can't be renamed or deleted. This keeps team-shared habits and team aggregates
  in later slices simple.
- **Sign-out is client-side:** sessions aren't stored, so signing out makes the app forget the
  session. A copied session stays valid until it expires, at most 60 minutes. This follows D5
  (no refresh tokens, no revocation list).
- **Role changes are not immediate:** they apply at the next sign-in, at most 60 minutes later.
  Managers and admins only ever see aggregates (Principle I), so a stale manager session can't
  reveal individual data.
- **Initial defaults:** the initial team is called "Administration" and the initial
  administrator's email address is `admin@teampulse.local`, both overridable through
  configuration.
- **Demo data:** sample teams and users for the walkthrough and the manager view are not
  created by this slice. Slice 7 or the walkthrough documentation decides how to provide enough
  team members to pass the minimum group size of 3.
- **Dependencies:** this slice relies on slice 2's session checking, role policies, error
  format, correlation, logging, health checks, local secret generation and app shell. It uses
  the Identity service's own database only.
