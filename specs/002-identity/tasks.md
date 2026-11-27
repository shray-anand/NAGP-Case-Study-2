---

description: "Task list for the Identity slice"
---

# Tasks: Identity

**Input**: design documents in `specs/002-identity/`: [plan.md](plan.md), [spec.md](spec.md),
[research.md](research.md), [data-model.md](data-model.md), [contracts/](contracts/) and
[quickstart.md](quickstart.md). The canonical API contract is
[`contracts/openapi/identity.yaml`](../../contracts/openapi/identity.yaml), already written in
the plan phase.

**Tests**: included, because the spec requires them (FR-037, FR-038, SC-004 to SC-008) and the
constitution's quality gates need unit, contract and authorization tests. Within each phase, write
the test tasks first and confirm they fail until the implementation lands.

**Contract test**: `ConformanceTests.Api_description_matches_the_contract` compares the whole
contract with the served document, so it can't pass until the last of the nine operations exists
(T072). Until then it is marked `[Fact(Explicit = true)]` (T026), so `dotnet test` and CI stay
green. At each earlier checkpoint, run it on its own with
`dotnet test --project services/identity/TeamPulse.Identity.Tests --filter-method "*Api_description_matches_the_contract" --explicit only`.
Its differences must list only operations that later stories add. T072 removes `Explicit`.

**Response shapes**: every integration test that checks a response body also checks it against
the contract with `IdentityFactory.AssertMatchesContract` (T016, T026), which covers what the
comparer doesn't (FR-037, Principle III).

**Organization**: tasks are grouped by user story (US1–US5 in spec.md), so each story can be built
and checked on its own. Versions come from research R1. Pin them only in
`Directory.Packages.props`, `package.json` and `dotnet-tools.json`.

**Field rules**: `data-model.md` is the canonical source for every column, rule and setting. Tasks
cite it as `data-model.md` §N `Entity.field` instead of repeating the constraints.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US5 in spec.md)

## Path conventions

The layout is in [plan.md](plan.md) under Project Structure (system design section 10):
- **Identity service:** `backend/services/identity/TeamPulse.Identity.Api/`, called `Api/` below
- **Identity tests:** `backend/services/identity/TeamPulse.Identity.Tests/`, called `Tests/` below
- **BuildingBlocks:** `backend/building-blocks/`
- **App:** `frontend/web/`
- **Local infrastructure:** `infra/local/` and `compose.yaml`

Run `dotnet` commands from `backend/`. On this machine Docker runs inside WSL: run `docker …` as
`wsl -d Ubuntu-24.04 --cd /mnt/c/Playground/NAGP/case-study-1 -- docker …`. The Identity
integration tests need `DOCKER_HOST` (T005).

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: add the new pins and tools, and make Docker reachable from the test runner (research
R1, R12, R13).

- [X] T001 Add the NuGet pins from research R1 to `backend/Directory.Packages.props`:
  - `Microsoft.EntityFrameworkCore` and `Microsoft.EntityFrameworkCore.Design` `10.0.15`
  - `Npgsql.EntityFrameworkCore.PostgreSQL` `10.0.3`
  - `Testcontainers.PostgreSql` `4.16.0`
- [X] T002 [P] Create `backend/.config/dotnet-tools.json` with the local tool `dotnet-ef` `10.0.15`.
  Run `dotnet tool restore` from `backend/`.
- [X] T003 [P] Add the package references to the Identity projects:
  - `Api/TeamPulse.Identity.Api.csproj`: `Microsoft.EntityFrameworkCore`,
    `Npgsql.EntityFrameworkCore.PostgreSQL`, and `Microsoft.EntityFrameworkCore.Design` with
    `PrivateAssets="all"`.
  - `Tests/TeamPulse.Identity.Tests.csproj`: `Testcontainers.PostgreSql`.

  Check that `backend/services/identity/Dockerfile` still restores, because it copies only the
  Api csproj before restore.
- [X] T004 [P] Set up API type generation in the app (research R12):
  - Add `openapi-typescript` `7.13.0` to `frontend/web/package.json` dev dependencies.
  - Add `"openapi-typescript": { "typescript": "$typescript" }` to the root `package.json`
    `overrides`.
  - Add a `generate` script:
    `openapi-typescript ../../contracts/openapi/identity.yaml -o src/lib/api/generated/identity.d.ts`.
  - Make `build`, `lint` and `test` run `generate` first.
  - Git-ignore `frontend/web/src/lib/api/generated/`.
  - Run `npm install` to update `package-lock.json`.

  If generation fails under TypeScript 6, apply the R12 fallback (hand-written types plus a
  Vitest check against the parsed YAML) and record it in research.md R15.
- [ ] T005 Make Docker reachable for Testcontainers on this machine (quickstart prerequisites,
  research R13):
  - In WSL, add the `tcp://127.0.0.1:2375` host to `/etc/docker/daemon.json`. If systemd passes
    `-H fd://`, override it with a drop-in.
  - Restart Docker, and set `DOCKER_HOST=tcp://localhost:2375` in the Windows user environment.
  - Confirm with `curl http://localhost:2375/version` from Windows.

  This is machine setup only: commit nothing for it.

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: the BuildingBlocks additions and the Identity core that every story uses: options,
the database, hashing, token issuing, validation, logging and the integration test harness.

**⚠️ CRITICAL**: no user story work can begin until this phase is complete.

### Tests for the foundation

- [X] T006 [P] Write `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/OpenApi/AnonymousSecurityTests.cs`.
  On a `TestApp` with one `AllowAnonymous` endpoint and one protected endpoint, the served document
  gives the anonymous operation `security: []` and leaves the protected one under the
  document-level `bearerAuth` (research R9). Assert on the raw served JSON (a `security` property
  holding an empty array), not on the parsed model: the comparer parses both documents with the
  same reader, so if that reader turned `[]` into null, the comparison would pass without proving
  anything.
- [X] T007 [P] Write `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Authentication/AuthFailureWriterTests.cs`.
  `AuthFailureLogging.Write(logger, AuthFailureReasons.InvalidCredentials)` and
  `Write(logger, AuthFailureReasons.Throttled)` each produce exactly one entry with
  `eventName = auth_failed` and the given `reason` (research R14). With an `attemptKey`, the
  entry carries `data-model.md` §6 `LogEvent.attemptKey` unchanged. Without one, the entry has no
  `attemptKey` property.
- [X] T008 [P] Add a case to `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Configuration/StartupValidationTests.cs`.
  A host whose hosted service throws in `StartAsync` makes `RunTeamPulse()` return 1, not crash
  (research R5).
- [X] T009 [P] Write `Tests/Unit/FieldValidationTests.cs`. Cover every rule in `data-model.md` §5:
  - `FieldRule.email`, including trimming, case and length 254
  - `FieldRule.password` for registration (12 and 128 characters counted as runes, not trimmed)
    and for sign-in (empty fails, 1024 runes passes, 1025 fails)
  - `FieldRule.displayName`, `FieldRule.name`, `FieldRule.teamId` (registration and user-list
    filter), `FieldRule.role`, `FieldRule.managedTeamId`, `FieldRule.status`, `FieldRule.page`
    and `FieldRule.pageSize`
  - the string parsing of query values from §5 "Binding": `page=abc` and `teamId=x` give field
    errors, not exceptions
  - that `errors` keys are the camelCase request field names
- [X] T010 [P] Write `Tests/Unit/SigningOptionsTests.cs` and `Tests/Unit/TokenIssuerTests.cs`.
  - **Options:** fail with the setting name and no key material when `Auth__PrivateKeyPem` is
    missing, isn't PEM, is under 2048 bits or doesn't match `Auth__PublicKeyPem` (research R3).
  - **Issuer:** the token's header is `alg: RS256`, and its claims match `data-model.md` §4:
    `Session.sub`, `Session.role`, `Session.team_id`, `Session.managed_team_id` (present only
    for managers), `Session.iss`, `Session.aud`, `Session.iat`, `Session.nbf`, and `Session.exp`
    60 minutes after `Session.iat`. `expiresAt` equals `exp`.
- [X] T011 [P] Write `Tests/Unit/DatabaseOptionsTests.cs`. Cover the connection string built from
  the `Database__*` settings in `data-model.md` §7 `ConfigurationSetting.name`: the default port
  5432, the default `SslMode` `Require`, and missing `Database__Host`, `__Name`, `__Username` or
  `__Password` failing with the setting name and no value.

### Implementation for the foundation

- [X] T012 [P] Create `backend/building-blocks/TeamPulse.BuildingBlocks/Contracts/PagedResponse.cs`:
  `PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total)`, serialised as
  `items`, `page`, `pageSize` and `total` (system design D17).
- [X] T013 Add an operation transformer to `backend/building-blocks/TeamPulse.BuildingBlocks/OpenApi/OpenApiSetup.cs`
  that sets `operation.Security = []` for endpoints with `IAllowAnonymous` metadata. Confirm that
  Microsoft.OpenApi 2.13 writes `security: []`. Record the outcome in research.md R15. Makes T006
  pass.
- [X] T014 In `backend/building-blocks/TeamPulse.BuildingBlocks/Authentication/AuthFailureLogging.cs`,
  make T007 pass:
  - Add `AuthFailureReasons.InvalidCredentials = "invalid_credentials"` and
    `AuthFailureReasons.Throttled = "throttled"`, the sign-in values of `data-model.md` §6
    `LogEvent.reason`.
  - Add a public `AuthFailureLogging.Write(ILogger logger, string reason, string? attemptKey = null)`
    that uses the same `LoggerMessage` (event 1001, `auth_failed`). The `attemptKey` parameter
    carries `data-model.md` §6 `LogEvent.attemptKey`, and is omitted from the entry when null.
- [X] T015 In `backend/building-blocks/TeamPulse.BuildingBlocks/TeamPulseDefaults.cs`, make
  `RunTeamPulse` return 1 for any exception thrown while the host starts, not only
  `OptionsValidationException`. The host has already logged it. Makes T008 pass.
- [X] T016 [P] Update the BuildingBlocks test helpers:
  - Add a `PrivateKeyPem` property (PKCS#8 PEM) to
    `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/TestTokens.cs`, and add
    `Auth:PrivateKeyPem` to a new `IdentitySettings` dictionary there. Don't add it to
    `AuthSettings`, which every service uses.
  - Move `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/TestApp.cs` to
    `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/TeamPulseTestHost.cs`, as a public
    class. Add `Microsoft.AspNetCore.TestHost` if the Testing project lacks it, and update every
    `TestApp` usage in `TeamPulse.BuildingBlocks.Tests`.
  - Add `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/ContractSchema.cs` (research
    R13). `ContractSchema.Load(serviceName)` reads `contracts/openapi/<service>.yaml` the way
    `OpenApiContractComparer` does. `Check(operationId, statusCode, JsonElement body)` returns
    every difference between the body and that response's schema:
    - missing required properties, and properties the schema doesn't declare (unless it allows
      `additionalProperties`)
    - wrong JSON types, `null` where the schema doesn't allow it, values outside an `enum`
    - malformed `uuid` and `date-time` strings
    - It resolves `$ref`, `allOf`, `oneOf` with `null`, type lists and `items`. Any other
      construct fails with "unsupported", so a gap can't pass silently.
  - Write `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Testing/ContractSchemaTests.cs`
    first, against a small inline YAML: one passing body, plus one failing case for each rule
    above.
- [X] T017 [P] Create `Api/Validation/EmailAddress.cs` (normalise and check format) and
  `Api/Validation/FieldValidation.cs` (collect errors, build `TypedResults.ValidationProblem`).
  - **Rules:** implement every field rule in `data-model.md` §5, with the messages given there:
    `FieldRule.email`, `FieldRule.password` (registration, and sign-in with its 1024 maximum),
    `FieldRule.displayName`, `FieldRule.teamId` (registration and user-list filter; format only
    here, existence is checked by the endpoint), `FieldRule.name`, `FieldRule.role`,
    `FieldRule.managedTeamId`, `FieldRule.status`, `FieldRule.page` and `FieldRule.pageSize`.
  - **Query values:** parse functions that take the raw query strings, per §5 "Binding", so
    endpoints bind `string?` and never rely on framework binding for query parameters.
  - **Correlation ID:** confirm that a `ValidationProblem` response carries `correlationId`. If it
    doesn't, route it through `IProblemDetailsService`, and record the outcome in research.md R15.
  - Makes T009 pass.
- [X] T018 [P] Create `Api/Security/PasswordHashing.cs` (research R2):
  - Wrap `PasswordHasher<User>` with `IterationCount = 210_000`.
  - Expose `Hash`, `Verify` (which returns whether a rehash is needed) and `VerifyDummy`, which
    checks against a hash computed once at startup.
  - The stored value is `data-model.md` §2 `User.password_hash`.
- [X] T019 [P] Create `Api/Security/SigningOptions.cs`, with its validator and binding to
  `data-model.md` §7 `ConfigurationSetting.name` = `Auth__PrivateKeyPem`, and
  `Api/Security/TokenIssuer.cs` (`JsonWebTokenHandler`, RS256, its own `CryptoProviderFactory`).
  The token issued is `data-model.md` §4 `Session.sub`, `Session.role`, `Session.team_id`,
  `Session.managed_team_id`, `Session.iss`, `Session.aud`, `Session.iat`, `Session.nbf` and
  `Session.exp`, with a 60-minute lifetime constant. It returns the contract's `Session`
  (`accessToken`, `tokenType`, `expiresAt`). Makes T010 pass.
- [X] T020 [P] Create `Api/Startup/DatabaseOptions.cs` with its validator and the connection
  string builder (`NpgsqlConnectionStringBuilder`). It binds `data-model.md` §7
  `ConfigurationSetting.name` for `Database__Host`, `Database__Port`, `Database__Name`,
  `Database__Username`, `Database__Password` and `Database__SslMode`. Add a comment that it moves
  to BuildingBlocks in slice 4. Makes T011 pass.
- [X] T021 Create the data classes and `Api/Data/IdentityDbContext.cs`, with explicit `snake_case`
  mapping, indexes and check constraints:
  - **`Api/Data/Team.cs`:** maps `data-model.md` §1 `Team.id`, `Team.name`,
    `Team.normalized_name` (unique) and `Team.created_at`.
  - **`Api/Data/User.cs`:** maps `data-model.md` §2 `User.id`, `User.email` (unique),
    `User.display_name`, `User.password_hash`, `User.role` (CHECK), `User.team_id` (FK, index),
    `User.managed_team_id` (FK, plus the manager CHECK constraint in §2), `User.status` (CHECK),
    `User.created_at` and `User.updated_at`, and the `(role, status)` index.
  - **`Api/Data/SignInThrottleRow.cs`:** maps `data-model.md` §3 `SignInThrottle.throttle_key`,
    `SignInThrottle.failure_count`, `SignInThrottle.window_started_at` and
    `SignInThrottle.locked_until`.
  - **IDs:** generated with `Guid.CreateVersion7()`.
- [X] T022 Generate the initial migration into `Api/Data/Migrations/` with
  `dotnet ef migrations add InitialIdentitySchema` from `backend/`. Review the generated SQL for
  the three CHECK constraints, the unique indexes and the foreign keys.
- [X] T023 Create `Api/Startup/DatabaseInitializer.cs`, an `IHostedService` registered before the
  web server (research R5). It waits for the database, with at most 60 s of retries that log only
  the exception type, then calls `Database.MigrateAsync`. The initial administrator is added in
  T039.
- [X] T024 [P] Create `Api/IdentityLog.cs` with a `LoggerMessage` definition for each event in
  `data-model.md` §6 `LogEvent.eventName`, except `auth_failed`, which uses T014's writer:
  `signed_in`, `user_registered`, `team_created`, `role_changed`, `status_changed` and
  `initial_admin_created`. Each uses the `LogEvent.level` given there and takes exactly the
  `LogEvent.fields` listed there: opaque IDs, plus the categorical `role` for `role_changed`
  and `status` for `status_changed`. Nothing else.
- [X] T025 Wire up `Api/Program.cs`:
  - the options from T019 and T020, with `ValidateOnStart`
  - `IdentityDbContext` with Npgsql
  - `PasswordHashing`, `TokenIssuer` and `DatabaseInitializer`
  - one `MapIdentityApi()` extension in `Api/IdentityEndpoints.cs` that each story adds its
    endpoints to, starting empty

  `Program` stays `public partial`, and it still ends with `return app.RunTeamPulse();`.
- [X] T026 Build the integration test harness:
  - **`Tests/Integration/PostgresFixture.cs`:** an xUnit v3 assembly fixture
    (`[assembly: AssemblyFixture]`) that starts one `postgres:18.6-alpine3.24` Testcontainer, plus
    `CreateDatabaseAsync()`, which returns a fresh `identity_<guid>` database per test class.
  - **`Tests/Integration/IdentityFactory.cs`:** a subclass of `TeamPulseFactory<Program>` that
    adds `TestTokens.Instance.IdentitySettings`, the `Database:*` settings for that database
    (`SslMode=Disable`) and a test `InitialAdmin:Password`. Its helpers:
    - `SeedUserAsync(email, displayName, password, role, teamId, managedTeamId?)` and
      `SeedTeamAsync(name)`, which insert directly through `IdentityDbContext` with
      `PasswordHashing`. Tests that precede US3 and US4 use these to create employees and
      managers.
    - Sign-in, reading users from the database, and setting a user's role or status directly.
    - `AssertMatchesContract(response, operationId)`, which reads the status and body and fails
      with every difference from `ContractSchema.Check` (T016).
    - **Log scan (research R13, SC-007):** the factory captures every log entry: the rendered
      message, every structured property and any exception text. Every helper above records the
      sensitive values it touches: email addresses, passwords, tokens and their signature
      segments, display names, team names and `X-Forwarded-For` addresses. Tests record any
      others with `Sensitive(value)`. On dispose, the factory fails if any captured entry
      contains a recorded value, compared ordinally and ignoring case (which also covers both
      email spellings).
    - **Distinctive test values:** helpers generate email addresses, display names and team
      names with a random suffix (for example `Ana 3f9c2a`), and test client addresses come from
      the documentation ranges `203.0.113.0/24` and `2001:db8::/32`. That way a match can only
      be a real leak, never ordinary framework text. The defaults `Administration` and
      `Administrator` aren't recorded. The same code paths log every team and user, so the
      generated values give the same coverage.
  - **Existing tests:** switch `Tests/ConformanceTests.cs` and `Tests/HealthTests.cs` to
    `IdentityFactory`. Mark `Api_description_matches_the_contract` `[Fact(Explicit = true)]`
    until T072 (see **Contract test** at the top).
- [X] T027 Write `Tests/Integration/SchemaTests.cs`:
  - The migration creates the three tables.
  - Inserting a manager without `managed_team_id`, or an employee with one, is rejected by the
    database (`data-model.md` §2 `User.managed_team_id`).
  - Inserting a second team whose `Team.normalized_name` equals another's is rejected.
- [X] T028 Update `compose.yaml` for `identity`:
  - Add `Database__Host: postgres`, `Database__Name: identity`, `Database__Username: identity_svc`
    and `Database__SslMode: Disable` (`data-model.md` §7 `ConfigurationSetting.name`).
  - Add `depends_on.postgres.condition: service_healthy` alongside `secrets-init`.

**Checkpoint**:
- `dotnet build` and `dotnet test` pass. The explicit contract test, run on its own, fails only
  on the nine operations not yet mapped.
- `docker compose up -d --wait --build` brings `identity` up healthy, with its schema migrated.

---

## Phase 3: User Story 1 - Sign in and out (Priority: P1) 🎯 MVP

**Goal**: the initial administrator exists on first start and can sign in through the app, see
their identity, and sign out. Sessions are accepted by every other service using only the public
key, and failed sign-ins are generic, throttled and counted.

**Independent Test**: on a fresh stack, sign in as `admin@teampulse.local` with the generated
password. The dashboard shows the administrator, the session passes the shared session check with
Identity stopped, and signing out returns to sign-in (quickstart steps 2, 6, 7 and 10).

### Tests for User Story 1

- [X] T029 [P] [US1] Write `Tests/Unit/ClientAddressTests.cs` (research R7):
  - no `X-Forwarded-For` header, so the connection address is used
  - one hop and two hops
  - fewer entries than hops, so the leftmost entry is used
  - spaces and IPv6 entries
  - a forged leftmost entry that is ignored
- [X] T030 [P] [US1] Write `Tests/Unit/ThrottleKeyTests.cs`:
  - `data-model.md` §3 `SignInThrottle.throttle_key` is 64 lowercase hex characters.
  - Two spellings of the same email address with the same client address give the same key.
  - Another client address gives a different key.
  - `data-model.md` §6 `LogEvent.attemptKey` is the first 16 characters of the key.
- [X] T031 [P] [US1] Write `Tests/Integration/InitialAdminTests.cs` (FR-028, FR-030):
  - The first start creates the team `Administration` and one active `admin`, logging
    `initial_admin_created` with no email address.
  - A second start with a different `InitialAdmin:Password` changes nothing.
  - An existing user with the configured email address is left untouched.
  - Two factories starting against one empty database end with exactly one administrator.
  - A missing or 11-character `InitialAdmin:Password` fails startup, naming the setting.
- [X] T032 [P] [US1] Write `Tests/Integration/SignInTests.cs`:
  - **Success:** returns `200` `Session`, with the claims checked as in T010. ` Admin@TeamPulse.local `
    works (the email edge case). Every response here, including the `400` and `401` problems, is
    checked with `AssertMatchesContract`.
  - **Generic failure:** an unknown email address, a wrong password and a deactivated account
    (set through the factory helper) each return `401` with identical `type`, `title`, `status`
    and `detail` (FR-012).
  - **Signals:** each failure produces exactly one `auth_failed` with
    `reason = invalid_credentials` (SC-008). No log entry contains the email address or the
    password.
  - **Validation:** a missing email address or password, or a 1025-character password, returns
    `400` with field errors, and writes no `auth_failed` and no throttle row.
  - **Rehash:** a stored hash with fewer iterations is replaced after a successful sign-in.
- [X] T033 [P] [US1] Write `Tests/Integration/ThrottleTests.cs` (FR-014, `data-model.md` §3):
  - 5 failures from one client address make the 6th attempt `throttled`, even with the correct
    password. The 6th logs `reason = throttled`.
  - The same email address from another `X-Forwarded-For` address still signs in.
  - Throttled attempts leave the row unchanged: neither `SignInThrottle.failure_count` nor
    `SignInThrottle.locked_until` moves.
  - A success deletes the row.
  - Failures spread over more than 15 minutes don't lock. Age `SignInThrottle.window_started_at`
    in the database to test this.
  - The lock ends when `SignInThrottle.locked_until` passes.
- [X] T034 [P] [US1] Write `Tests/Integration/TimingTests.cs` (SC-006, FR-012):
  - Run 21 unknown-email and 21 wrong-password failures, interleaved, each from its own
    `X-Forwarded-For` address. Assert that the medians differ by less than 20%.
  - Lock one email and client address pair, then run 21 throttled attempts against it,
    interleaved with the others. Assert that their median is also within 20% of the
    wrong-password median, which shows the dummy hash runs on the throttled path.
- [X] T035 [P] [US1] Write `Tests/Integration/MeTests.cs`:
  - `GET /api/identity/me` returns the caller's `Account`, with the team name, and `managedTeam`
    null for a non-manager (FR-026). The body passes `AssertMatchesContract`.
  - No token returns `401`, with one `auth_failed` of reason `missing_token`.
- [X] T036 [P] [US1] Write `Tests/Integration/CrossServiceAcceptanceTests.cs` (SC-004, research
  R13):
  - Sign in as the administrator, and as a manager seeded with `SeedUserAsync`.
  - Dispose the `IdentityFactory`.
  - Start a `TeamPulseTestHost` with only `TestTokens.Instance.AuthSettings`, and a protected
    endpoint that returns `CallerContext`.
  - Each token is accepted, and the `UserId`, `Role`, `TeamId` and `ManagedTeamId` match.
  - **Tampered session** (spec edge case): the manager's token with `role` changed to `admin`
    in its payload, and the original signature kept, gets `401`.
- [X] T037 [P] [US1] Write the app tests in `frontend/web/src/tests/`:
  - **`session.test.ts`:** stores and restores from `sessionStorage`, and discards corrupt or
    expired entries. Covers `data-model.md` §9 `AppSession.accessToken`, `AppSession.expiresAt`,
    `AppSession.userId`, `AppSession.role`, `AppSession.teamId`, `AppSession.managedTeamId`,
    `AppSession.displayName` and `AppSession.teamName`.
  - **`return-to.test.ts`:** accepts `/x?y=1`. Rejects `//evil`, `/\evil`, `https://evil` and
    `javascript:`.
  - **`navigation.test.ts`:** the links per role, as in `contracts/web-routes.md`.
  - **`api-client.test.ts`:** adds the bearer header. A 401 to a request that carried a token
    clears the session and redirects with `returnTo`. A 401 from `POST /sessions` doesn't. Parses
    `errors` from a problem.
  - **`guards.test.ts`:** the `(app)` guard redirects with no session or an expired one. The
    `(public)` guard redirects a signed-in user.
  - **`signin.test.ts`:** a `400` shows each field error under its field and in the summary
    (FR-036). A `401` shows the generic failure message, never the problem body, and stores no
    session. Success stores the session, loads `/me`, and goes to a safe `returnTo`, or to `/`
    when `returnTo` is missing or unsafe.
  - **`layout.test.ts` (update):** the header shows the display name, role, team and Sign out
    when signed in, and only the product name when signed out.

### Implementation for User Story 1

- [X] T038 [P] [US1] Create `Api/Security/ClientAddress.cs` (the pure resolver) and
  `Api/Security/SignInOptions.cs`, which binds `data-model.md` §7 `ConfigurationSetting.name` =
  `SignIn__TrustedProxyHops` with a range of 1–5 and a default of 1. Register it in
  `Api/Program.cs` with `ValidateOnStart`. Makes T029 pass.
- [X] T039 [US1] Create `Api/Startup/InitialAdminOptions.cs`, binding `data-model.md` §7
  `ConfigurationSetting.name` for `InitialAdmin__Email`, `InitialAdmin__TeamName` and
  `InitialAdmin__Password`. The password is required and checked with `FieldRule.password`
  (registration rule, `data-model.md` §5). Register it in `Api/Program.cs` with
  `ValidateOnStart`. Then extend `Api/Startup/DatabaseInitializer.cs` with the bootstrap step from
  research R5: one transaction, find or create the team, create the administrator with the
  display name constant `Administrator` (`data-model.md` §7), treat a unique violation as already
  done, and log `initial_admin_created`. Makes T031 pass.
- [X] T040 [US1] Create `Api/Security/SignInThrottle.cs` (research R6):
  - `IsLockedAsync(key)`.
  - `RecordFailureAsync(key)`: the atomic raw SQL `INSERT … ON CONFLICT … DO UPDATE` over
    `data-model.md` §3 `SignInThrottle.failure_count`, `SignInThrottle.window_started_at` and
    `SignInThrottle.locked_until`, plus the bounded cleanup of expired rows.
  - `ClearAsync(key)`.
  - Key derivation for `SignInThrottle.throttle_key`, and for `data-model.md` §6
    `LogEvent.attemptKey`.

  The constants are 5 failures, a 15-minute window and a 15-minute lock. Makes T030 pass.
- [X] T041 [US1] Create `Api/Accounts/SignInEndpoint.cs`: `POST /api/identity/sessions`,
  anonymous. Follow the order in research R6 and the lifecycle in `data-model.md` §3:
  1. Validate with `data-model.md` §5 `FieldRule.email` and `FieldRule.password` (sign-in rule,
     at most 1024 characters). A validation failure is `400`. It isn't a failed sign-in, so it
     records nothing and writes no `auth_failed`.
  2. Normalise the email address, resolve the client address, and derive
     `SignInThrottle.throttle_key` and `LogEvent.attemptKey`.
  3. **Locked** (`SignInThrottle.locked_until > now`): run `VerifyDummy` so the attempt takes
     as long as any other failure (FR-012), write `auth_failed` with `data-model.md` §6
     `LogEvent.reason` = `throttled`, and return the generic `401`. Don't call `RecordFailureAsync`: the row stays unchanged.
  4. Load the user, then verify the password, or run `VerifyDummy` when there's no such user.
  5. Treat a deactivated `User.status` as a failure. The password has already been verified, so
     the timing matches.
  6. **Invalid credentials** (unknown user, wrong password or deactivated): call
     `RecordFailureAsync`, write `auth_failed` with `LogEvent.reason` = `invalid_credentials`,
     and return the generic `401` problem from the contract.
  7. On success, rehash if needed, clear the throttle row, issue the token and log `signed_in`.

  Declare `.Produces`/`.ProducesProblem` for exactly the contract's responses (200, 400, 401).
  Makes T032–T034 pass.
- [X] T042 [US1] Create `Api/Accounts/MeEndpoint.cs`: `GET /api/identity/me` returns the
  contract's `Account` for `CallerContext.UserId`, joining both team names. The responses are 200
  and 401. Makes T035 and T036 pass.
- [X] T043 [US1] Update `infra/local/secrets-init/secrets-init.sh` (research R10):
  - Generate `InitialAdmin__Password` into the `identity` folder, as `data-model.md` §8
    `LocalSecretSet.files` gives it for `secrets-identity`: 32 random bytes, base64url, 43
    characters. Never print its value.
  - Add the `smoke` consumer with the files that `LocalSecretSet.files` lists for
    `secrets-smoke`: `superuser_password`, the four `<service>_db_password` files and the same
    `InitialAdmin__Password` value.
  - Add the top-up step: write each missing file to a temporary name and rename it, never changing
    an existing file, and log one line for each file added.
- [X] T044 [US1] Update the Compose and settings files:
  - **`compose.yaml`:** add the `secrets-smoke` volume, mounted as `data-model.md` §8
    `LocalSecretSet.mountedInto` gives it: into `secrets-init` at `/out/smoke`, and into the
    `smoke` service at `/run/secrets/teampulse:ro` instead of `secrets-postgres`. Keep the path,
    because `db-isolation` and `health` read from it.
  - **`.env.example`:** document every new setting in `data-model.md` §7
    `ConfigurationSetting.name`, with the secrets only as "generated" comments.
- [X] T045 [P] [US1] Create `frontend/web/src/lib/session.svelte.ts`, a `Session` class with
  `$state` fields for `data-model.md` §9 `AppSession.accessToken`, `AppSession.expiresAt`,
  `AppSession.userId`, `AppSession.role`, `AppSession.teamId`, `AppSession.managedTeamId`,
  `AppSession.displayName` and `AppSession.teamName`.
  - Decode the claims from the token payload.
  - Persist under `sessionStorage` key `teampulse.session`, wrapped in try/catch.
  - Provide `isValid`, `signIn(session)`, `setProfile(account)` and `signOut()`.
- [X] T046 [P] [US1] Create `frontend/web/src/lib/return-to.ts`, the safe-path check from
  `contracts/web-routes.md`, and `frontend/web/src/lib/navigation.ts`, the links per role.
- [X] T047 [US1] Create `frontend/web/src/lib/api/client.ts`, typed with the generated
  `src/lib/api/generated/identity.d.ts` (research R12):
  - The bearer header.
  - The 401 rule from `contracts/web-routes.md`.
  - An `ApiProblem` error with `status`, `detail`, `fieldErrors` and `correlationId`.
  - A generic message for network failures and `5xx`.
- [X] T048 [P] [US1] Create `frontend/web/src/lib/components/FormField.svelte` (label, input and
  field error, with `aria-describedby`) and `frontend/web/src/lib/components/ErrorSummary.svelte`.
  Use runes and `$props` only, and style with tokens only, so the token-usage test passes.
- [X] T049 [US1] Restructure the routes:
  - Move `frontend/web/src/routes/+page.svelte` to `frontend/web/src/routes/(app)/+page.svelte`.
    The dashboard shows the display name, role and team from the session.
  - Add `frontend/web/src/routes/(app)/+layout.ts` (the guard, with `returnTo`) and
    `frontend/web/src/routes/(public)/+layout.ts` (redirects signed-in users to `/`).
- [X] T050 [US1] Create `frontend/web/src/routes/(public)/signin/+page.svelte`:
  - Email and password fields through `FormField`, with `ErrorSummary` for a `400`'s field
    errors (FR-036).
  - A `401` shows the generic failure message.
  - Signs in through `POST /sessions`, loads `GET /me`, then goes to a safe `returnTo` or `/`.

  Makes `signin.test.ts` (T037) pass.
- [X] T051 [US1] Update `frontend/web/src/routes/+layout.svelte`:
  - The header shows the display name, the role and the team name, plus a Sign out button.
  - Sign out runs `session.signOut()`, then `goto('/signin', { replaceState: true })`.
  - The navigation comes from `navigation.ts` for the session's role.

  Makes T037 pass.
- [X] T052 [US1] Add the smoke checks:
  - **`infra/local/smoke/src/registry.ts`:** add `identity` to `CHECK_NAMES`. Add a separate
    named-only list that holds `signin-load`, which `all` skips, and accept those names in
    `infra/local/smoke/src/main.ts`.
  - **`infra/local/smoke/src/checks/identity.ts`:** the US1 steps: read
    `/run/secrets/teampulse/InitialAdmin__Password`, sign in as the administrator, check that the
    token's claims have `role=admin`, that `GET /api/identity/me` returns the administrator, and
    that a wrong password and an unknown email address give identical 401 bodies apart from
    `correlationId` and `traceId`.
  - **`infra/local/smoke/src/checks/signin-load.ts`:** 50 administrator sign-ins at once. Print
    the p95 and fail above 2 s (SC-003).
- [X] T053 [US1] Add a **Signing in** section to `README.md`. Cover the initial administrator's
  email address, the command that reads the generated password (FR-029, research R10), sign-out,
  the 60-minute session, and the throttle.

**Checkpoint**:
- Quickstart steps 1, 2, 6, 7 and 10 pass.
- `docker compose run --rm smoke identity` and `smoke signin-load` pass.
- The US1 tests pass. The explicit contract test lists only the operations US2 to US4 add.

---

## Phase 4: User Story 2 - Administrator sets up teams (Priority: P1)

**Goal**: administrators create teams and see member counts. Anyone can list team names.

**Independent Test**: as the initial administrator, create two teams. Both appear in the admin
list and in `GET /api/identity/teams`. Employee and manager sessions get `403` on the admin
operations (quickstart step 3).

### Tests for User Story 2

- [X] T054 [P] [US2] Write `Tests/Integration/AdminAuthorizationMatrixTests.cs` (FR-038, SC-005,
  research R13):
  - Enumerate `EndpointDataSource` for every route under `/api/identity/admin`, and assert the set
    isn't empty.
  - For each route, with a placeholder UUID in `{userId}` and a minimal JSON body, an employee
    token and a manager token get `403` and no token gets `401`. The employee and manager are
    created with `SeedUserAsync`.
  - The set grows automatically when US4 adds its endpoints.
- [X] T055 [P] [US2] Write `Tests/Integration/TeamTests.cs`:
  - **Create:** `POST /admin/teams` returns `201` `AdminTeam` with `memberCount` 0, and logs
    `team_created`.
  - **Duplicates:** ` platform engineering ` after "Platform Engineering" returns `409`, through
    `data-model.md` §1 `Team.normalized_name`.
  - **Name rule:** empty and 61-character names return `400`, field `name`, per `data-model.md` §5
    `FieldRule.name`.
  - **Admin list:** `GET /admin/teams` is ordered by name, and the initial team shows 1 member.
    `memberCount` counts only active users (`data-model.md` §1).
  - **Public list:** `GET /teams` works without a token and returns only `id` and `name`, paged
    per `data-model.md` §5 `FieldRule.page` and `FieldRule.pageSize`. `pageSize=101` and
    `page=abc` each return a `400` `ValidationProblem` with the field name.
  - **Shapes:** every response above passes `AssertMatchesContract`.
- [X] T056 [P] [US2] Write `frontend/web/src/tests/admin-teams.test.ts`:
  - The team table renders.
  - Creating a team adds a row.
  - A 409 shows the problem's `detail` under the name field.
  - The `(app)/admin` guard sends a non-admin to `/`.

### Implementation for User Story 2

- [X] T057 [US2] Create `Api/Admin/AdminEndpoints.cs`: the `/api/identity/admin` route group with
  `RequireAuthorization(Policies.Admin)`, registered from `MapIdentityApi()`. Then create
  `Api/Admin/TeamAdminEndpoints.cs` with:
  - `GET /admin/teams` (`PagedResponse<AdminTeam>`, with an active member count)
  - `POST /admin/teams` (validated with `data-model.md` §5 `FieldRule.name`, unique through
    `data-model.md` §1 `Team.normalized_name`, `409` on conflict, `201`, logs `team_created`)

  Bind `page` and `pageSize` as strings and parse them with T017's functions (`data-model.md` §5
  "Binding"). Declare exactly the contract's responses. Makes T054 and T055 (admin part) pass.
- [X] T058 [US2] Create `Api/Teams/TeamListEndpoint.cs`: `GET /api/identity/teams`, anonymous,
  ordered by name, `PagedResponse<TeamRef>`, with responses 200 and 400. Bind `page` and
  `pageSize` as strings, as in T057. Makes the rest of T055 pass.
- [X] T059 [US2] Create the admin area shell:
  - **`frontend/web/src/routes/(app)/admin/+layout.ts`:** non-admins go to `/`.
  - **`frontend/web/src/routes/(app)/admin/+page.svelte`:** links to Teams and Users, plus a note
    that role and status changes apply at the user's next sign-in, within 60 minutes (FR-024).
- [X] T060 [US2] Create `frontend/web/src/routes/(app)/admin/teams/+page.svelte`: the team table
  (name, members, created), paged, plus the create form using `FormField` and showing field
  errors. Makes T056 pass.
- [X] T061 [US2] Extend `infra/local/smoke/src/checks/identity.ts`:
  - Create the team `Smoke Checks`, or accept a 409, then find it through
    `GET /api/identity/teams` without a token.
  - Check that `GET /api/identity/admin/teams` lists it.

**Checkpoint**:
- Quickstart step 3 passes.
- The authorization matrix covers both team endpoints.
- The explicit contract test's remaining differences are only the registration and user-admin
  operations.

---

## Phase 5: User Story 3 - Employee registers into a team (Priority: P1)

**Goal**: a visitor registers into an existing team as an employee and is signed in straight
away.

**Independent Test**: with a team created, register through the app. You are signed in as an
employee of that team, and signing out and back in works (quickstart step 4).

### Tests for User Story 3

- [X] T062 [P] [US3] Write `Tests/Integration/RegistrationTests.cs`:
  - **Success:** returns `201` `Session` with `Location: /api/identity/me`. The new user is
    `employee`, `active` and in the chosen team. The claims match, and `user_registered` is
    logged. Signing in again with the same credentials works.
  - **Duplicates:** a duplicate email address in another case and with spaces returns `409`, with
    the generic message from `data-model.md` §5 (`User.email` is unique).
  - **Validation:** each field returns `400` with its field name: `data-model.md` §5
    `FieldRule.email`, `FieldRule.displayName`, `FieldRule.password` (11 and 129 characters) and
    `FieldRule.teamId` (a malformed ID, and an unknown team). Nothing is stored.
  - **Elevated roles:** a body with `"role":"admin"` and `"managedTeamId"` still creates an
    employee with no managed team (FR-002).
  - **Shapes:** the `201`, `400` and `409` responses pass `AssertMatchesContract`.
- [X] T063 [P] [US3] Write `frontend/web/src/tests/register.test.ts`:
  - The team choices come from every page of `/teams`.
  - Field errors from a 400 appear under the matching fields.
  - A 409 shows its detail.
  - Success stores the session and goes to `/`.

### Implementation for User Story 3

- [X] T064 [US3] Create `Api/Accounts/RegistrationEndpoint.cs`: `POST /api/identity/registrations`,
  anonymous.
  - Validate with `data-model.md` §5 `FieldRule.email`, `FieldRule.displayName`,
    `FieldRule.password` and `FieldRule.teamId`, then check that the team exists.
  - Insert with `User.role` = `employee`, `User.status` = `active` and `User.managed_team_id` null
    (`data-model.md` §2). Map a unique violation on `User.email` to `409`.
  - Hash with `PasswordHashing`, issue the token, return `201` with `Location`, and log
    `user_registered`.
  - The responses are 201, 400 and 409. Makes T062 pass.
- [X] T065 [US3] Create `frontend/web/src/lib/teams.ts`, which reads every page of
  `GET /api/identity/teams` with `pageSize=100`. Then create
  `frontend/web/src/routes/(public)/register/+page.svelte`: email, display name, password (the
  rule shown as a hint) and a team select, through `FormField` and `ErrorSummary`. On success it
  stores the session, loads `/me` and goes to `/`. Makes T063 pass.
- [X] T066 [US3] Extend `infra/local/smoke/src/checks/identity.ts`:
  - Register `smoke-<random>@teampulse.local` into `Smoke Checks` with a random 20-character
    password.
  - Sign in as that user, and check that the token's `role` is `employee` and its `team_id` is
    the team's.
  - Check that the user gets `403` from `GET /api/identity/admin/teams`.
- [X] T067 [US3] Add a **Registering** section to `README.md`: the steps, the password rule, and
  that a team must exist first.

**Checkpoint**: quickstart step 4 passes, and the explicit contract test's remaining differences
are only the three user-admin operations.

---

## Phase 6: User Story 4 - Administrator assigns roles and managed teams (Priority: P2)

**Goal**: administrators list users, change roles and managed teams, and deactivate or reactivate
accounts. There is always at least one active administrator.

**Independent Test**: register an employee, then make them a manager of a team. Their next session
carries `role=manager` and `managed_team_id`. A non-administrator can't list users or change roles
(quickstart step 5).

### Tests for User Story 4

- [X] T068 [P] [US4] Write `Tests/Unit/AdminChangeRulesTests.cs` (research R8, `data-model.md` §2
  state transitions):
  - **`manager`:** requires a managed team.
  - **Other roles:** clear the managed team.
  - **No-op:** setting the same role and team, or the same status, is detected as no change.
  - **Last administrator:** demoting or deactivating the last active administrator is refused.
  - **Self-change:** allowed when another active administrator exists.
  - **Inactive administrators:** a deactivated administrator doesn't count as active.
- [X] T069 [P] [US4] Write `Tests/Integration/UserAdminTests.cs`:
  - **List:** `GET /admin/users` filters by `teamId`, `role` and `status`, pages, and orders by
    display name and then ID. `managedTeam` names are included.
  - **To manager:** `PUT …/role` to `manager` without `managedTeamId`, or with an unknown one,
    returns `400` (field `managedTeamId`). With a valid team it returns `200`, and the next sign-in
    carries `managed_team_id`. A session issued before the change keeps its old claims.
  - **Away from manager:** changing back to `employee` or to `admin` clears `User.managed_team_id`.
  - **Status:** `PUT …/status` to `deactivated` makes sign-in fail generically. Reactivating
    restores it.
  - **Last administrator:** demoting or deactivating the only active administrator returns `409`.
  - **Race:** with two administrators, two parallel requests in which each demotes the other end
    with at least one active administrator.
  - **Unknown user:** an unknown `userId` returns `404`, and so does a malformed one.
  - **Malformed filters:** `teamId=x`, `role=boss` and `page=abc` each return a `400`
    `ValidationProblem` naming the field. An unknown but well-formed `teamId` returns an empty
    page.
  - **Shapes:** every response passes `AssertMatchesContract`.
  - **No-op:** returns `200` with no audit event.
  - **Audit:** `role_changed` and `status_changed` are logged with `actorId`.
- [X] T070 [P] [US4] Write `frontend/web/src/tests/admin-users.test.ts`:
  - The filters update the URL query, and the URL query restores the filters.
  - Choosing `manager` shows the required managed-team select.
  - A 409 shows its detail.
  - The page shows the next-sign-in note.

### Implementation for User Story 4

- [X] T071 [P] [US4] Create `Api/Admin/AdminChangeRules.cs`, the pure rules over `data-model.md`
  §2 `User.role`, `User.managed_team_id` and `User.status`, plus the administrator invariant.
  Makes T068 pass.
- [X] T072 [US4] Create `Api/Admin/UserAdminEndpoints.cs` in the `/admin` group:
  - **`GET /admin/users`:** every query parameter is bound as a string and validated with
    `data-model.md` §5 `FieldRule.teamId` (user-list filter), `FieldRule.role`,
    `FieldRule.status`, `FieldRule.page` and `FieldRule.pageSize`. Returns
    `PagedResponse<AdminUser>`.
  - **Routes:** `{userId:guid}`, so a malformed ID is `404` (`data-model.md` §5 "Binding").
  - **`PUT /admin/users/{userId}/role`:** validated with `FieldRule.role` and
    `FieldRule.managedTeamId`.
  - **`PUT /admin/users/{userId}/status`:** validated with `FieldRule.status`.
  - **Both `PUT`s:** run in a transaction that takes `pg_advisory_xact_lock` first (research R8),
    then load the target (`404`), apply `AdminChangeRules` (`409` with the detail from research
    R8), and set `User.updated_at`. Log `role_changed` or `status_changed` only when something
    changed.
  - Declare exactly the contract's responses. Makes T069 pass, and completes the contract test
    and the authorization matrix.
  - Remove `Explicit = true` from `ConformanceTests.Api_description_matches_the_contract`, so it
    runs in every `dotnet test` from now on.
- [X] T073 [US4] Create `frontend/web/src/routes/(app)/admin/users/+page.svelte`:
  - The user table (display name, email, role, team, managed team, status), paged.
  - The team, role and status filters, reflected in the URL query.
  - Per-row role controls with a managed-team select when the role is `manager`, and a
    deactivate or reactivate button.
  - The next-sign-in note (FR-024) and problem details for 400 and 409.

  Makes T070 pass.
- [X] T074 [US4] Extend `infra/local/smoke/src/checks/identity.ts`:
  - Check that the smoke user gets `403` from `GET /api/identity/admin/users`.
  - As the administrator, make the smoke user a manager of `Smoke Checks`.
  - Sign in as the smoke user again, and check `role=manager` and `managed_team_id`.
- [X] T075 [US4] Add an **Administration** section to `README.md`: teams, users, roles and
  managed teams, deactivation, the delay until the next sign-in, and the last-administrator rule.

**Checkpoint**:
- Quickstart steps 3–5 pass.
- `ConformanceTests` passes in full, including `Api_description_matches_the_contract`, which is
  no longer explicit.
- The authorization matrix covers all five admin operations (SC-005).

---

## Phase 7: User Story 5 - See my own account (Priority: P3)

**Goal**: any signed-in user sees their own account and nobody else's.

**Independent Test**: as an employee, request your own account. It returns your details, and no
operation available to an employee returns another person's account (quickstart step 9).

### Tests for User Story 5

- [X] T076 [P] [US5] Write `Tests/Integration/OwnAccountPrivacyTests.cs` (FR-027, US5-2, US5-3):
  - Seed a second user with `SeedUserAsync`.
  - For every endpoint outside `/api/identity/admin`, enumerated from `EndpointDataSource`, call
    it with an employee token and a manager token, and assert that no response body contains the
    second user's ID or email address.
  - Requests for an existing and a non-existing user ID under `/admin` get identical `403` bodies,
    apart from `correlationId` and `traceId`.
  - `GET /api/identity/teams` with a token returns only `id` and `name`.
  - `GET /me` as a manager returns `managedTeam`.

### Implementation for User Story 5

- [X] T077 [US5] Add a **Your account** card to `frontend/web/src/routes/(app)/+page.svelte`,
  loaded from `GET /me`: display name, email address, role, team and, for managers, managed team.
  Add a matching case to `frontend/web/src/tests/layout.test.ts` or a new `dashboard.test.ts`.

**Checkpoint**: every story is functional on its own, and the quickstart steps 1–7 pass.

---

## Phase 8: Polish & cross-cutting concerns

**Purpose**: privacy checks across all stories, documentation, CI and the full quickstart run.

- [X] T078 [P] Write `Tests/Integration/LogPrivacyTests.cs` (SC-007, FR-039):
  - Run a full flow: register, sign in, a failed sign-in, a throttled sign-in, team creation, and
    role and status changes.
  - Scan every captured log entry, explicitly in this test, for each value `data-model.md` §6
    forbids: the email addresses in both spellings, the passwords, each token and its signature
    segment, the `AQAAAA` hash prefix, the display names, the team names and the
    `X-Forwarded-For` client addresses. Expect zero hits.
  - Assert exactly one `auth_failed` per failed sign-in (SC-008).
  - Every other test class is covered by `IdentityFactory`'s scan on dispose (T026). This test
    proves the full flow in one place.
- [X] T079 Extend `infra/local/smoke/src/checks/identity.ts` with the last step:
  - Query Loki (`http://loki:3100/loki/api/v1/query_range`, the last 10 minutes) for this run's
    email address, password and access token, retrying for up to 15 s for ingestion.
  - Expect zero matches.
- [X] T080 [P] Update `docs/architecture/system-design.md` section 8: list `/signin`, `/register`,
  `/admin`, `/admin/teams` and `/admin/users` among the routes (plan, re-check after Phase 1).
- [X] T081 [P] Update `CLAUDE.md`:
  - **Repository status:** slice 3 is built.
  - **Commands:** the new smoke checks `identity` and `signin-load`, the `generate` step inside
    the web `build`, `lint` and `test` scripts, `dotnet tool restore` for `dotnet-ef`, and the
    `DOCKER_HOST` requirement for `dotnet test` on this machine.
- [X] T082 Update `.github/workflows/ci.yml`:
  - **.NET job:** confirm the Identity integration tests run, since GitHub-hosted Ubuntu runners
    have Docker.
  - **Node job:** runs the `generate` step through `build`.
  - **Compose job:** runs `smoke` (`all`, which now includes `identity`).
- [X] T083 Run every quickstart step (1–11) on a fresh `down -v` stack, and also upgrade a stack
  from slice 2 secrets. Record in a new `research.md` section R15 ("Implementation findings"):
  - the confirmations (R9's two open points, R12's generator result)
  - any deviations, with their reasons
  - the measured `signin-load` p95 and the `TimingTests` medians

  Run gitleaks on the working tree to confirm that no generated password or key was committed.

---

## Dependencies & execution order

### Phase dependencies

| Phase | Depends on | Notes |
|---|---|---|
| Setup (Phase 1) | nothing | T005 is needed before any Identity integration test runs |
| Foundational (Phase 2) | Setup | Blocks every story |
| US1 (Phase 3) | Foundational | The MVP. It adds `secrets-init` and the smoke wiring that later stories extend, and the app session that every page uses |
| US2 (Phase 4) | Foundational. Its app tasks need US1's session, client and guards (T045–T049) | The API part is independent of US1 |
| US3 (Phase 5) | US2's `GET /teams` (T058) for the team choices. Its app tasks need US1's session and client | |
| US4 (Phase 6) | US2's `/admin` group (T057). Its smoke step needs US3's smoke user (T066) | |
| US5 (Phase 7) | US1's `/me` (T042). Its test enumerates every endpoint, so run it after US4 | |
| Polish (Phase 8) | every story | |

### Within each story

- Write the tests first and confirm they fail.
- Options and pure rules come before the data access, which comes before the endpoints. Then the
  app, then the smoke check and the README.
- Each endpoint declares exactly the response codes in `contracts/openapi/identity.yaml`, so the
  contract test narrows as you go.
- Validate against quickstart.md at each checkpoint.

### Parallel opportunities

- **Setup:** T002–T004 after T001.
- **Foundational:** tests T006–T011 together. Then T012, T016–T020 and T024 together, before
  T021–T023 and T025–T028.
- **US1:** tests T029–T037 together. Then T038, T045, T046 and T048 together. The backend
  (T039–T044) and the app (T045–T051) can proceed side by side.
- **US2:** tests T054–T056. Then the backend (T057, T058) alongside the app (T059, T060).
- **US3:** tests T062 and T063. Then T064 alongside T065.
- **US4:** tests T068–T070, then T071. Then T072 alongside T073.
- **Polish:** T078, T080 and T081.

## Parallel example: User Story 1

```text
# Tests first, together:
Task: "ClientAddressTests.cs in backend/services/identity/TeamPulse.Identity.Tests/Unit/"
Task: "ThrottleKeyTests.cs in backend/services/identity/TeamPulse.Identity.Tests/Unit/"
Task: "InitialAdminTests.cs, SignInTests.cs, ThrottleTests.cs, TimingTests.cs, MeTests.cs, CrossServiceAcceptanceTests.cs in .../Tests/Integration/"
Task: "session, return-to, navigation, api-client, guards tests in frontend/web/src/tests/"
# then, in parallel:
Task: "ClientAddress.cs + SignInOptions.cs in .../Api/Security/"
Task: "session.svelte.ts in frontend/web/src/lib/"
Task: "return-to.ts + navigation.ts in frontend/web/src/lib/"
Task: "FormField.svelte + ErrorSummary.svelte in frontend/web/src/lib/components/"
```

## Implementation strategy

### MVP first (User Story 1)

1. Phase 1 (Setup), then Phase 2 (Foundational).
2. Phase 3 (US1). **Stop and validate:**
   - The initial administrator signs in through the app, and the dashboard shows them.
   - The session passes the cross-service acceptance test.
   - Failed sign-ins are generic and throttled.
   - `smoke identity` passes.

### Incremental delivery

1. **US2:** teams, which unblock registration.
2. **US3:** self-registration. The walkthrough's "user registers" step now works.
3. **US4:** roles and managed teams. Slice 7's manager view can now have a manager.
4. **US5:** own-account privacy checks and the account card.
5. **Polish:** log privacy, docs, CI and the full quickstart run.

Each story ends at a checkpoint that can be committed separately.

## Notes

- Never add a `Co-Authored-By` trailer when committing. Commit only when the user asks.
- Keep BuildingBlocks free of domain types. `PagedResponse<T>` is a contract primitive (D17).
  `DatabaseOptions` stays in Identity until slice 4.
- Never log an email address, display name, team name, password, hash, token or client address.
  Use opaque IDs and `attemptKey` only (`data-model.md` §6).
- Record any deviation from research.md, such as a generator fallback, in research.md R15 in the
  same task.
