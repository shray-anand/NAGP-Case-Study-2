# Research: Identity

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

Versions were checked on 2026-11-26 against nuget.org and the npm registry. The rule from slice 2
still applies: a pin must be a stable release at least two weeks old.

## R1. New pins

| Component | Pin | Notes |
|---|---|---|
| `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Design` | `10.0.15` (2026-11-10) | Same patch as the runtime and the ASP.NET Core packages. `Design` is a private asset of the API project, used only to create migrations |
| `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.3` (2026-10-28) | Requires EF Core 10.0.13 or later. `10.0.4` (2026-11-20) is too new |
| `Testcontainers.PostgreSql` | `4.16.0` (2026-10-08) | `4.17.0` (2026-11-16) is too new. The container image is `postgres:18.6-alpine3.24`, the same one Compose uses |
| `dotnet-ef` (local tool, `backend/.config/dotnet-tools.json`) | `10.0.15` | Creates migrations. It isn't needed at runtime or in the image |
| `openapi-typescript` | `7.13.0` (2026-02-11) | Its peer dependency says `typescript ^5.x`. The root `overrides` maps it to the workspace's TypeScript 6.0.3, which still has the programmatic API the generator uses (R12) |
| `PasswordHasher<T>` | ASP.NET Core 10 shared framework | `Microsoft.Extensions.Identity.Core.dll` ships in `Microsoft.AspNetCore.App`, which is confirmed on this machine. No package needed |
| `Microsoft.IdentityModel.JsonWebTokens` | Comes in through JwtBearer `10.0.15` | Not referenced directly |

**Sources:**
- [Npgsql EF Core 10.0 release notes](https://www.npgsql.org/efcore/release-notes/10.0.html)
- [Npgsql.EntityFrameworkCore.PostgreSQL on nuget.org](https://www.nuget.org/packages/Npgsql.EntityFrameworkCore.PostgreSQL)
- [Testcontainers.PostgreSql on nuget.org](https://www.nuget.org/packages/Testcontainers.PostgreSql)
- [openapi-typescript releases](https://github.com/openapi-ts/openapi-typescript/releases)
- [openapi-typescript 2026 roadmap](https://github.com/openapi-ts/openapi-typescript/discussions/2559)

## R2. Password hashing

- **Decision:** ASP.NET Core Identity's `PasswordHasher<User>` from the shared framework, with
  `PasswordHasherOptions.IterationCount = 210_000`.
  - **Format:** version 3, which is PBKDF2 with HMAC-SHA512, a 128-bit salt and a 256-bit
    subkey. The algorithm, the iteration count and the salt are stored inside the hash.
  - **Upgrading:** `VerifyHashedPassword` returns `SuccessRehashNeeded` when the stored
    iteration count is lower than the configured one. Sign-in then saves a new hash.
  - **Unknown email address:** sign-in verifies the submitted password against a dummy hash
    computed once at startup, so an unknown address costs the same as a wrong password (FR-012).
    A throttled attempt does the same.
  - **Password rules (FR-004):** 12 to 128 characters, counted as Unicode scalar values (runes).
    The password isn't trimmed. There is no other composition rule.
- **Rationale:**
  - 210,000 iterations of PBKDF2-HMAC-SHA512 is the OWASP Password Storage Cheat Sheet
    recommendation. The framework default of 100,000 is below it.
  - The comparison is constant-time, and the format is self-describing, so the iteration count
    can be raised later without breaking stored hashes.
  - On a current x64 core one hash takes about 100 ms. 50 sign-ins at once on 4 cores finish
    in about 1.3 s, which is inside SC-003.
- **Alternatives considered:**
  - **Argon2id** (OWASP's first choice): needs a third-party package. With the memory cost it
    needs (19 MiB or more per hash), 50 sign-ins at once would exceed the 192 MB container limit.
  - **`Rfc2898DeriveBytes.Pbkdf2` by hand:** the same primitive, but the format, the version
    marker and the rehash logic would be our own code.
  - **bcrypt:** a third-party package, and it truncates passwords at 72 bytes, which conflicts
    with the 128-character limit.

## R3. Token issuing

- **Decision:** `JsonWebTokenHandler.CreateToken(SecurityTokenDescriptor)` with `SigningCredentials`
  over an `RsaSecurityKey` loaded from `Auth__PrivateKeyPem`, algorithm `RS256`.
  - **Claims:**
    - `sub`, `role`, `team_id`, and `managed_team_id` for managers only
    - `iss` and `aud` from the shared `Auth__Issuer` and `Auth__Audience`
    - `iat`, `nbf` and `exp`, where `exp` is `iat` + 60 minutes
  - **Lifetime:** a code constant, because system design section 5 fixes it, so it isn't
    configuration.
  - **Response:** `accessToken`, `tokenType` (`Bearer`) and `expiresAt` (FR-015).
  - **Startup checks:** an Identity-local `SigningOptions` binds `Auth__PrivateKeyPem`. Startup
    fails, naming the setting and never its value, when the key:
    - is missing
    - isn't an RSA private key in PEM format
    - is shorter than 2048 bits
    - doesn't match `Auth__PublicKeyPem`, compared as SubjectPublicKeyInfo bytes
  - **Key factory:** the key gets its own `CryptoProviderFactory`, the same pattern slice 2 used
    for validation (slice 2 research R18).
  - **Validating its own tokens:** Identity checks the sessions sent to `/me` and `/admin` with
    the same BuildingBlocks JwtBearer setup as every other service.
- **Rationale:**
  - `JsonWebTokenHandler` is the handler that JwtBearer itself uses in .NET 8 and later, and it
    is already a dependency.
  - The matching-key check turns a mismatched secret set into a clear startup error. Without it,
    every token would fail somewhere else at runtime.
- **Alternatives considered:**
  - **`JwtSecurityTokenHandler`:** the legacy handler.
  - **Hand-built JWTs:** security-critical code we would have to own.
  - **`kid` and key rotation:** D5 has one key and no JWKS. Rotation means redeploying with a
    new pair.

## R4. Data access

- **Decision:** EF Core 10 with the Npgsql provider, a single `IdentityDbContext`, and code-first
  migrations in `Data/Migrations/`.
  - **Naming:** tables and columns are mapped explicitly to `snake_case` names in
    `OnModelCreating`.
  - **Uniqueness:** case-insensitive uniqueness comes from normalised columns with unique
    indexes: `users.email` stores the normalised address, `teams.normalized_name` the
    normalised name.
  - **IDs:** UUIDv7, from `Guid.CreateVersion7()`. They are opaque and time-ordered.
  - **Connection:** an Identity-local `DatabaseOptions` (`Database__Host`, `__Port`, `__Name`,
    `__Username`, `__Password`, `__SslMode`) builds the connection string with
    `NpgsqlConnectionStringBuilder`. It moves to BuildingBlocks in slice 4, when Habit needs it.
  - **TLS:** `Database__SslMode` defaults to `Require`, which RDS needs because it sets
    `rds.force_ssl`. Compose sets `Disable`, because the local Postgres has no certificate.
- **Rationale:**
  - EF Core is the mainstream choice for .NET. Habit, Event Tracking and Challenge will need it
    in slice 4 for aggregates and the outbox, so choosing it here sets one data-access style.
  - EF Core 9 and later take a database lock while migrating, so two ECS tasks starting together
    don't race.
  - Normalised columns keep the rule in our code and need no extension. `citext` needs
    `CREATE EXTENSION`.
- **Alternatives considered:**
  - **Dapper plus SQL scripts:** fine for three tables, but slice 4 would bring a second
    data-access style, and the migration runner would be our own code.
  - **`citext`:** an extension to install, and it hides the normalisation rule in the database.
  - **`EFCore.NamingConventions`:** an extra package for three tables.

## R5. Startup: migrations and the initial administrator

- **Decision:** a `DatabaseInitializer` hosted service. It is registered before the web server,
  so it finishes before the service accepts requests. It:
  1. Waits for the database, retrying for up to 60 s with backoff. Each attempt logs only the
     exception type, never the connection string.
  2. Applies the pending migrations.
  3. Creates the initial team and administrator, if needed. In one transaction:
     - If a user with `InitialAdmin__Email` exists, it does nothing (FR-030).
     - Otherwise it finds the team named `InitialAdmin__TeamName`, or creates it.
     - It then creates the administrator in that team: display name `Administrator`, role
       `admin`, status `active`, and the hash of `InitialAdmin__Password`.
     - It logs `initial_admin_created` with the user ID and no email address.
     - A unique-index violation, from a second task doing the same at the same moment, counts
       as "already created".
- **BuildingBlocks change:** `RunTeamPulse` returns exit code 1 for any exception that stops
  the host from starting, not only `OptionsValidationException`. The host has already logged the
  failure. Without this change, an unhandled startup exception crashes the runtime with exit code
  139 (slice 2 research R18), and Compose and ECS restart the container either way.
- **Compose:** `identity` now also depends on `postgres` being `service_healthy`.
- **Health:** `/health` stays a liveness probe. A database outage after startup doesn't take
  the task out of the ALB, so requests fail with 500, the API-failure alarm counts them, and
  the task isn't restarted for nothing.
- **Rationale:** there's no separate migration job to deploy in ECS or to order in Compose. The
  same image does the same thing in both places (Principle V).
- **Alternatives considered:**
  - **A migration bundle run as a one-off ECS task or a Compose init container:** an extra
    deployment step. Slice 2 R7 also found problems with one-shot init containers in Compose.
  - **Creating the administrator from the README by hand:** fails FR-028.

## R6. Sign-in throttle

- **Decision:** a `sign_in_throttles` table keyed by `throttle_key`. The key is the lowercase hex
  SHA-256 of the normalised email address, a `|` separator and the client address (R7).
  - **Columns:** `failure_count`, `window_started_at` and `locked_until`.
  - **Order of a sign-in:**
    1. Read the throttle row. If `locked_until > now`, the attempt is **throttled**: verify
       against the dummy hash (R2), log `auth_failed` with reason `throttled`, and return the
       generic 401. Throttled attempts don't add to the count and don't extend the lock.
    2. Load the user by normalised email, then verify the password, or the dummy hash if there
       is no such user. If the user doesn't exist, the password is wrong, or the account is
       deactivated, run one atomic upsert:
       ```sql
       INSERT … ON CONFLICT (throttle_key) DO UPDATE SET
         failure_count = CASE WHEN window expired THEN 1 ELSE failure_count + 1 END,
         window_started_at = CASE WHEN window expired THEN now ELSE window_started_at END,
         locked_until = CASE WHEN new count >= 5 THEN now + 15 min ELSE NULL END
       ```
       Then log `auth_failed` with reason `invalid_credentials` and return the generic 401.
    3. On success, delete the row, issue the token and log `signed_in`.
  - **Cleanup:** the failure upsert also deletes rows whose window and lock have both expired,
    with a `LIMIT`, so the table stays small without a background job.
  - **Limits:** 5 failures within a 15-minute window, then a 15-minute lock. These are code
    constants from FR-014.
  - **Generic failure:** the status, `type`, `title` and `detail` are identical for every
    failure, and so is the body apart from `correlationId` and `traceId`.
- **Rationale:**
  - Postgres keeps the counter correct across two ECS tasks and across restarts. The upsert is
    one atomic statement, so concurrent failures can't lose counts.
  - Hashing the key means unknown addresses, which can be mistyped passwords, are never stored
    in readable form.
  - Throttled attempts don't extend the lock. If they did, a user who keeps retrying would never
    get back in.
- **Alternatives considered:**
  - **ASP.NET Core rate limiting middleware:** partitions are in memory per process, and it
    counts requests, not failures.
  - **A lock flag on the user:** locks the owner out from every client, which the clarification
    rules out.
  - **Plain-text email and address columns:** store personal data that isn't needed.

## R7. Client address

- **Decision:** a pure function, `ClientAddress.Resolve(remoteAddress, xForwardedFor, trustedHops)`.
  - **Rule:** take the entry `trustedHops` places from the right of `X-Forwarded-For`. With fewer
    entries than that, take the leftmost one. With no header, take the connection's remote
    address.
  - **Setting:** `SignIn__TrustedProxyHops` defaults to `1`. That is local, where nginx appends
    `$remote_addr`. The AWS stack sets `2`: CloudFront appends the viewer address, then the ALB
    appends the CloudFront edge address.
  - **Scope:** only the sign-in throttle uses it.
- **Rationale:**
  - The entries on the right were added by our own proxies, so a caller can't forge them. The
    ALB accepts only CloudFront traffic with the origin-verify header (D3), and the local gateway
    is the only published port.
  - A pure function is easy to unit test, and it doesn't change `HttpContext` for the rest of the
    pipeline.
- **To check in slice 9:** compare the resolved address with the caller's real address on the
  deployed stack. That deployment is also when `2` gets set in the CDK service environment.
- **Alternatives considered:**
  - **`UseForwardedHeaders` with `ForwardLimit`:** works, but it rewrites the remote address and
    scheme for every request, and middleware order with `UseTeamPulseDefaults` becomes
    something to get right.
  - **CloudFront's `CloudFront-Viewer-Address` header:** needs an origin request policy, and
    there's no local equivalent.
  - **The leftmost entry:** the caller controls it.

## R8. Keeping at least one active administrator

- **Decision:** role changes and status changes run in a transaction that first takes
  `pg_advisory_xact_lock(<constant>)`.
  - **Check:** a pure rule, `AdminChangeRules`. If the change removes an active administrator,
    whether by demoting them or by deactivating them, the number of active administrators other
    than the target must be at least 1. Otherwise the request fails with `409 Conflict` and the
    detail "The platform must keep at least one active administrator."
  - **Other rules:**
    - `manager` requires a `managedTeamId` that exists, otherwise `400`.
    - Any other role clears the managed team (FR-020).
    - Setting the same role or status again is allowed and returns `200` with no change and no
      audit event.
- **Rationale:** the lock serialises every change that could affect the admin count, and the
  lock is held only for the length of a short transaction. The rule itself stays a pure function
  with its own unit tests.
- **Alternatives considered:**
  - **`SELECT … FOR UPDATE` on the admin rows:** correct, but harder to reason about when the
    target is or isn't one of the locked rows.
  - **`SERIALIZABLE` isolation:** needs retry handling around every change.
  - **A database trigger:** hides the rule from the code and the tests.

## R9. API shape

- **Decision:** nine operations under `/api/identity`. The full contract is
  [`contracts/openapi/identity.yaml`](../../contracts/openapi/identity.yaml).

  | Operation | Access | Purpose |
  |---|---|---|
  | `POST /sessions` | anonymous | Sign in (FR-008 to FR-015) |
  | `POST /registrations` | anonymous | Register and get a session (FR-001 to FR-007) |
  | `GET /teams` | anonymous | Team IDs and names (FR-017) |
  | `GET /me` | any role | Own account (FR-026) |
  | `GET /admin/teams` | admin | Teams with member counts (FR-018) |
  | `POST /admin/teams` | admin | Create a team (FR-016) |
  | `GET /admin/users` | admin | Paged and filtered user list (FR-019) |
  | `PUT /admin/users/{userId}/role` | admin | Role and managed team (FR-020, FR-021) |
  | `PUT /admin/users/{userId}/status` | admin | Deactivate or reactivate (FR-022) |

- **Authorization:** every operation that returns someone else's account, or changes anything
  other than one's own session, sits in one route group, `/admin`, with
  `RequireAuthorization(Policies.Admin)`. A test enumerates the group's endpoints (R13), so a new
  admin endpoint is covered automatically. There's no endpoint that takes a user ID outside
  `/admin`, so an employee's or manager's request fails with 403 before any lookup. The response
  therefore can't confirm whether an account exists (US5-2).
- **Sign-out:** no endpoint. Sessions aren't stored (D5, spec assumption).
- **Lists:** they return `PagedResponse<T>` (`items`, `page`, `pageSize`, `total`), added to
  BuildingBlocks as D17 requires.
  - `page` starts at 1, and `pageSize` defaults to 20 with a maximum of 100.
  - Teams are ordered by name, users by display name and then ID.
  - The registration page reads every page of `/teams`.
- **Validation:** explicit validation functions in Identity, which trim first and then check
  lengths and formats. They return `ValidationProblem`, `400` with `errors: { field: [message] }`,
  keyed by the request's camelCase field names so the app can show field-level messages (FR-036).
  The DataAnnotations validation built into .NET 10 is not used, because it would check lengths
  before trimming.
  - **Binding:** query parameters are bound as strings and parsed by those functions, because a
    framework binding failure (`page=abc`) returns a bare `400` without `errors`. `{userId}` has
    a `guid` route constraint, so a malformed ID is `404`, like an unknown one.
- **Unknown properties:** ignored, which is the System.Text.Json default. A `role` sent to
  `/registrations` has no effect (FR-002), and a test asserts that.
- **Status codes:**
  - `201` for registration (with `Location: /api/identity/me`) and for team creation
  - `409` for a duplicate email address, a duplicate team name and the last-admin rule
  - `404` for an unknown `userId` under `/admin`
  - `401` for every sign-in failure
- **Anonymous operations in the served document:** a BuildingBlocks operation transformer sets
  `security: []` on endpoints with `IAllowAnonymous` metadata. The contract says the same, and
  the slice 2 comparer already compares per-operation security.
- **To confirm at implementation:**
  - Microsoft.OpenApi 2.13 writes an empty `Security` list as `security: []`.
  - `TypedResults.ValidationProblem` goes through `IProblemDetailsService`, so it carries
    `correlationId`.
- **Alternatives considered:**
  - **`POST /login`, `POST /users`:** `POST /users` mixes anonymous registration with the admin
    list's resource.
  - **One `GET /teams` whose fields depend on the role:** two response shapes behind one
    operation complicate the contract and the generated types.
  - **`PATCH /admin/users/{id}`:** one body that mixes role and status makes the validation
    combinations harder to state. Two `PUT`s map one-to-one to FR-020 and FR-022.

## R10. Initial administrator secret

- **Decision:**
  - **Locally:** `secrets-init` generates `InitialAdmin__Password` (32 random bytes,
    base64url, 43 characters) into the `identity` consumer folder. The README reads it with
    `docker compose exec identity cat /run/secrets/teampulse/InitialAdmin__Password` (FR-029).
  - **In AWS:** a generated Secrets Manager secret, injected into the Identity task as
    `InitialAdmin__Password` (slice 9).
  - **Top-up:** after the existing all-or-nothing generation, `secrets-init` adds any file that a
    later slice introduced and the current set lacks. It writes each one to a temporary name and
    renames it, and never changes an existing file. This is how installations from slice 2 get
    the new password without `down -v`.
  - **Smoke consumer:** a new `secrets-smoke` volume holds exactly what the smoke checks need:
    the Postgres superuser and service passwords for `db-isolation`, under the same file names as
    before, plus `InitialAdmin__Password`. The `smoke` service mounts it instead of
    `secrets-postgres`.
- **Rationale:**
  - It follows D15: generated, never committed, never in an image, and each container mounts only
    its own volume.
  - There's no password change in this slice, so the secret stays the documented way to sign in
    as the initial administrator.
- **Alternatives considered:**
  - **Printing the password in the Identity log once:** breaks FR-028 and FR-039.
  - **A fixed default password:** a committed credential.
  - **Mounting `secrets-identity` into smoke:** exposes the signing key.

## R11. Sessions in the app

- **Decision:**
  - **State:** `src/lib/session.svelte.ts` exports one `Session` class instance with `$state`
    fields: the token, the expiry and the decoded claims. Svelte 5 allows runes in `.svelte.ts`
    modules, and the constitution forbids stores.
  - **Persistence:** the session is kept in `sessionStorage`, so it survives a reload, is
    limited to one tab, and is gone when the tab closes.
  - **Claims for display:** the token payload is base64url-decoded for `role`, `team_id`,
    `managed_team_id` and `exp`. The app doesn't verify the signature, because the services do.
  - **Names:** the display name and team name come from `GET /me` after sign-in. The header shows
    the role from the session, because that's what the services enforce until the session ends.
- **Guards:**
  - **`(app)/+layout.ts` `load`:** with no session, or an expired one, it redirects to
    `/signin?returnTo=<path and query>`.
  - **`(app)/admin/+layout.ts`:** sends non-admins to `/`. This is a convenience only (FR-033).
  - **`(public)/+layout.ts`:** sends signed-in users to `/`.
  - **SPA mode:** with `ssr = false`, universal `load` functions run in the browser, so
    `redirect()` works.
- **Return path:** `returnTo` is accepted only if it starts with a single `/`. A value starting
  with `//` or `/\`, or containing a scheme, falls back to `/`. This prevents an open redirect.
- **Unauthenticated responses (FR-035):** the API client clears the session and navigates to
  `/signin?returnTo=<current page>` when a request that carried a token gets 401. A 401 from
  `POST /sessions` is a failed sign-in, not an ended session.
- **Sign-out (US1-6):** clear the session, then `goto('/signin', { replaceState: true })`. The
  back button lands on a guarded route, which redirects again.
- **Rationale:**
  - `sessionStorage` limits exposure on shared machines and needs no code to sync tabs.
  - Route groups keep each guard in one place.
- **Alternatives considered:**
  - **`localStorage`:** survives closing the browser and needs `storage` events to sync sign-out
    across tabs.
  - **Memory only:** a reload signs the user out.
  - **An HttpOnly cookie:** Identity would set it and every service would have to accept it,
    plus CSRF protection. D5 and the CloudFront setup forward `Authorization`.

## R12. API types in the app

- **Decision:**
  - **Generation:** `openapi-typescript` generates `src/lib/api/generated/identity.d.ts` from
    `contracts/openapi/identity.yaml`, in a `generate` script that `build`, `lint` and `test` run
    first. The output is git-ignored.
  - **Client:** a small hand-written `client.ts`, about 80 lines over `fetch`. It is typed with
    the generated `paths` and `components` types, adds the bearer header, handles 401 and parses
    `application/problem+json` into a typed error with field messages.
  - **Docker build:** the gateway image build already has the repository root as its context, so
    `contracts/` is available there.
- **Rationale:**
  - System design section 7 says the frontend generates its types from the contracts.
  - The openapi-typescript maintainers' 2026 roadmap deprecates `openapi-fetch`, so this plan
    doesn't add it.
- **Risk:** the `typescript ^5.x` peer range (R1). If generation fails under TypeScript 6, the
  fallback is to hand-write the types for the nine operations, with a Vitest test that checks
  their property names against the parsed YAML.
- **Alternatives considered:**
  - **`openapi-fetch`:** being deprecated.
  - **`@hey-api/openapi-ts`:** generates a runtime client, and its configuration changed
    incompatibly in 2026.
  - **Hand-written types only:** they drift from the contract.

## R13. Testing

- **Decision:**
  - **Integration tests:** a real Postgres, through an xUnit v3 assembly fixture that starts one
    `postgres:18.6-alpine3.24` Testcontainer.
    - Each test class creates its own database, `CREATE DATABASE identity_<guid>`, and
      `IdentityFactory`, a subclass of `TeamPulseFactory<Program>`, points the service at it.
    - `IdentityFactory` also adds the settings Identity needs: the database settings, the
      private key, now exposed by `TestTokens`, and an initial admin password.
  - **Authorization matrix (FR-038, SC-005):** the test reads the app's `EndpointDataSource`,
    selects every endpoint under `/api/identity/admin`, and asserts that it returns 403 for an
    employee token and a manager token, and 401 for no token.
  - **Cross-service acceptance (SC-004):** sign in through `IdentityFactory`, then dispose it,
    so Identity is stopped. Then start `TeamPulseTestHost` (slice 2's `TestApp`, moved into
    `BuildingBlocks.Testing`) with only `Auth__Issuer`, `Auth__Audience` and `Auth__PublicKeyPem`,
    and a protected endpoint that returns the `CallerContext`. The token is accepted, and the
    user ID, role, team and managed team come through.
    - Habit, Event Tracking, Challenge and Insight all validate through this same
      `AddTeamPulseDefaults` path, which their conformance tests already prove.
    - Slice 4 adds the first call to a real protected operation.
  - **Timing (SC-006):** 21 failures with unknown email addresses and 21 with wrong passwords,
    interleaved and each from its own client address, so the throttle doesn't trigger. The test
    asserts that the medians differ by less than 20%.
  - **Response shapes (FR-037, Principle III):** slice 2's comparer checks paths, operations,
    status codes and security, but not bodies. A `ContractSchema` helper in
    `BuildingBlocks.Testing` loads the same YAML with Microsoft.OpenApi and checks a response
    body against the schema of its operation and status: required properties, no undocumented
    properties, JSON types, `null` only where allowed, enums, and the `uuid` and `date-time`
    formats. It supports only the constructs the contracts use (`$ref`, `allOf`, `oneOf` with
    `null`, type lists, `items`, `additionalProperties`). Every integration test that checks a
    response also checks its shape, so a DTO that drifts from the contract fails a test.
    - **Rejected:** a JSON Schema validator package (a new dependency for what the comparer's
      parser already gives us), and extending the comparer to compare the generated schemas
      (ASP.NET Core's schema names and nullability encoding differ from the hand-written
      contract, so the diff would be noise).
  - **Log privacy (SC-007):** `IdentityFactory` captures every log entry. Its helpers record
    every sensitive value a test uses: email addresses, passwords, tokens and their signature
    segments, display names, team names and `X-Forwarded-For` addresses. When the factory is
    disposed, it fails the test class if any captured entry contains one of them, so the whole
    suite is covered. `LogPrivacyTests` adds one full flow with explicit assertions. The
    `identity` smoke check runs the same search in Loki for its own values.
  - **Auth-failure count (SC-008):** each failed sign-in in the tests produces exactly one
    captured `auth_failed` entry.
- **Docker on this machine:** Docker runs in WSL, and Windows has no Docker CLI. The daemon
  listens once on `tcp://127.0.0.1:2375` as well as its socket, and `DOCKER_HOST=tcp://localhost:2375`
  is set on Windows. WSL forwards `localhost` (quickstart step 1). CI runners have Docker, so
  nothing changes there.
- **Smoke checks:**
  - **`identity`** (part of `all`): the walkthrough's identity steps through the gateway, plus
    the Loki log search.
    - It reuses one team called `Smoke Checks`: it creates the team, or finds it on 409.
    - It creates users named `smoke-<random>@teampulse.local`. Teams can't be deleted, so
      repeated runs add only users.
  - **`signin-load`** (only when named): 50 sign-ins at once as the initial administrator. It
    reports the p95 and fails it above 2 s (SC-003). It's kept out of `all` so CI on small
    runners doesn't flake.
- **Rationale:** the risky behaviour belongs to Postgres: the upsert, the advisory lock, the
  unique indexes and the migrations. It must be tested on Postgres.
- **Alternatives considered:**
  - **SQLite as a test double:** different SQL and locking behaviour.
  - **The Compose Postgres:** not published to the host, and the tests would share data with the
    running stack.
  - **Skipping DB tests without Docker:** skipped tests hide failures.

## R14. Logging and signals

- **Decision:**
  - **`auth_failed`:** reasons `invalid_credentials` (an unknown email address, a wrong password,
    or a deactivated account) and `throttled` are added to `AuthFailureReasons` in
    BuildingBlocks. `AuthFailureLogging` gets a public
    `Write(ILogger, string reason, string? attemptKey = null)`, so the alarm's one log metric
    filter keeps counting one event name.
  - **`attemptKey`:** each sign-in failure entry also carries `attemptKey`, the first 16 hex
    characters of the throttle key. Operators can link repeated attempts with it without seeing
    the email address or the client address.
  - **Audit events:** `IdentityLog` defines `user_registered` (`userId`, `teamId`), `signed_in`
    (`userId`), `team_created` (`teamId`, `actorId`), `role_changed` (`userId`, `actorId`,
    `role`), `status_changed` (`userId`, `actorId`, `status`) and `initial_admin_created`
    (`userId`, `teamId`), as in data model section 6.
    They carry no email address, no display name and no team name.
  - **Never logged:** client addresses. They are personal data, and the throttle doesn't need
    them in logs.
- **Rationale:** FR-013, FR-039 and SC-008. The events are countable later through CloudWatch
  metric filters, like `auth_failed`.
- **Alternatives considered:**
  - **A separate `sign_in_failed` event name:** the existing alarm wouldn't count it unless a
    second filter were added.
  - **Logging the reason detail** (unknown email vs wrong password): it helps attackers who can
    read logs and adds nothing to the alarm.

## R15. Implementation findings

Recorded during `/speckit-implement` on 2026-11-26.

### Confirmations

- **R9, `security: []`:** Microsoft.OpenApi 2.13 writes an empty `Security` list as
  `security: []`. `AnonymousSecurityTests` asserts it on the raw served JSON.
- **R9, `ValidationProblem` and `correlationId`:** `TypedResults.ValidationProblem` goes through
  `IProblemDetailsService`, so every `400` carries `correlationId` and `traceId`. Every
  validation response in the integration tests passes `AssertMatchesContract`, which requires
  `correlationId`. No rerouting was needed.
- **R12, generator:** `openapi-typescript` 7.13.0 generates the types under TypeScript 6.0.3
  through the root `overrides` entry, so the hand-written fallback isn't needed. The first
  `npm install` still nested a TypeScript 5.9.3 peer copy under `frontend/web`. Removing that
  lockfile entry and installing again applied the override (`npm explain typescript` shows
  "peer overridden"). `npm ls typescript` crashes on overridden peers, which is an npm bug.
- **R5, the startup wait:** EF Core wraps a transient connection failure in
  `InvalidOperationException`, so the first version's retry loop never retried. It showed up when
  Docker restarted Identity before Postgres, because restart policies ignore `depends_on`. The
  wait now opens a plain `NpgsqlConnection`. `DatabaseStartupTests` starts the service before its
  database exists.

### Deviations

| Planned | Built | Why |
|---|---|---|
| `$lib/...` imports in the app | `#lib/...` subpath imports with explicit `.ts` extensions (`frontend/web/package.json` `imports`) | SvelteKit 3 removed the `$lib` alias in favour of package.json subpath imports. TypeScript doesn't add extensions to subpath-import targets |
| `goto(…, { replaceState: true })` | `goto(…, { replace: true })`, and `reset: false` for filter changes | SvelteKit 3 deprecates `replaceState` and has no `keepFocus` or `noScroll` |
| EF Core packages as listed in R1 | Also `Microsoft.EntityFrameworkCore.Relational` 10.0.15, pinned and referenced directly | `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.3 depends on Relational 10.0.4, which conflicts with EF Core 10.0.15 (MSB3277, an error under warnings-as-errors) |
| Connection string from R4 | Also `GssEncryptionMode=Disable` | Npgsql probes GSS encryption first, and the Alpine image has no `libgssapi_krb5`, so every new connection logged a load error. No TeamPulse database uses Kerberos |
| `Api_description_matches_the_contract` marked `Explicit` until T072 (T026) | Not marked | The test is inherited from the shared `ServiceConformanceTests`, so the attribute can't change per service without changing the base class for every service. All nine operations landed in the same implementation run, so it passes in full |
| US5-3: identical `403` bodies apart from `correlationId` and `traceId` | Also apart from `instance` | `instance` echoes the caller's own request path, which contains the ID they sent. It says nothing about whether that account exists |
| Teams "ordered by name" (R9) | Ordered by `normalized_name COLLATE "C"`, then `id`. Users by `display_name`, then `id` | A fixed collation gives the same order whatever locale the database was created with |
| T005: Docker reachable over `tcp://127.0.0.1:2375` | Not done on this machine | Changing the WSL daemon's configuration needs the developer's own approval. Until then, the Identity tests run in an SDK container that mounts `/var/run/docker.sock` from WSL; Testcontainers works there unchanged |

### Measurements

Measured on the development laptop (13th Gen Intel Core i5-1345U: 2 performance and 8 efficiency
cores, 12 threads, under WSL 2):

- **One PBKDF2-HMAC-SHA512 at 210,000 iterations** (`openssl kdf`): 0.29 to 0.41 s. R2 assumed
  about 0.1 s. One administrator sign-in through the gateway takes 0.41 to 0.65 s.
- **Parallelism:** 12 sign-ins at once take 1.3 to 1.8 s each, so about 4 to 5 hashes run
  in parallel on this CPU.
- **`signin-load` (SC-003):** p50 5384 ms, **p95 6423 ms**, max 6560 ms. **SC-003 (p95 under 2 s) is
  not met on this machine.** The cost is the hash itself: about 50 × 0.35 s spread over 4 to 5
  effective cores. Meeting it here would need fewer iterations, which R2 rejects. Re-measure on
  the ECS Fargate task size in slice 9 before changing R2.
- **`TimingTests` medians (SC-006):** wrong password 306.0 ms, unknown email 300.7 ms,
  throttled 316.2 ms, all within 4% of each other (the limit is 20%). Run alone with
  `--filter-class "*TimingTests" --output Detailed` to print them.

### Verification run

- **Upgrade from a slice 2 secret set:** `secrets-init` logged "added missing secret file" for
  `identity/InitialAdmin__Password` and the six `smoke/*` files. The existing files were
  unchanged, every service stayed healthy, and Identity migrated and created the administrator. A
  second start added nothing.
- **Fresh `down -v` stack, quickstart steps 1–5, 7, 8, 10 and 11 through the API:** all as
  documented. That includes the 409s, the field errors, the session claims, deactivation, the
  last-administrator refusal and six identical 401 bodies. A seventh attempt with the correct
  password was refused. The logs had five `invalid_credentials` and two `throttled` entries with one
  `attemptKey`, and no line with the email address or the password.
  - **Step 10:** exit code 1, naming `Auth__PrivateKeyPem` with no key material.
  - **Step 11:** a restart created no second administrator, and `down -v` produced a new password.
- **Not run:** the browser parts of steps 2–6. No browser automation was available in this session.
  Those behaviours are covered by the app's Vitest suite: the session, the guards, `returnTo`,
  sign-out, the navigation, and the sign-in, registration, teams, users and dashboard pages.
- **Tests:** `dotnet test` gave 315 passed across the seven projects, run in an SDK container
  against the WSL Docker socket. The Node workspaces' `build`, `lint` and `test` all pass, with 78
  app tests. `smoke all` passes, including the Loki search.
- **gitleaks** (v8.30.1, `dir` mode over the files git would commit) found no leaks. A test's fake
  attempt key had matched the generic API-key rule, and was changed to a plainly non-secret value.

## R16. Restructuring after review: domain model, shared plumbing, conventions

The owner reviewed the built slice and asked for three changes. System design D16 was revised and
D18 and D19 were added before the code changed.

- **Identity is a domain model (D16, revised).** Identity had been a transaction script. It now has
  one project with `Domain/`, `Application/`, `Infrastructure/` and `Api/` folders.
  - **`User` aggregate:** no public setters. `Register`, `CreateAdministrator`, `ChangeRole`,
    `ChangeStatus` and `ReplacePasswordHash` enforce the manager and managed-team rule and the
    last-active-administrator rule (FR-020, FR-023). Refusals throw `DomainException` with a
    `DomainRule`.
  - **Other aggregates and value objects:** `Team` (name rules, normalised name) and the value
    objects `EmailAddress`, `UserRole` and `AccountStatus`. They are stored as strings through EF
    Core value converters.
  - **Application layer:** one handler class per use case, with no mediator library. Handlers
    return `Result<T>`; `Api/` maps failures to the same ProblemDetails as before.
    `AdministratorChange` takes the advisory lock, counts the other active administrators and
    calls the aggregate.
  - **Infrastructure layer:** repositories for the aggregates, the unit of work (which turns a
    unique violation into `DuplicateKeyException`) and read-side queries that bypass the
    aggregates. Users reference teams by ID only, so the queries join explicitly.
  - **Behaviour:** the contract, the schema and the migration are unchanged.
    `dotnet ef migrations has-pending-model-changes` reports no changes.
- **Shared plumbing (D18).**
  - **`TeamPulse.BuildingBlocks.Persistence`** (new) holds the database options and validator, the
    generic `DatabaseInitializer<TContext>` with `IDatabaseSeeder<TContext>` hooks, the
    unique-violation check and the EF Core log filters. Identity's initial administrator is now a
    seeder that calls an application handler. The startup events moved with the initializer:
    `DatabaseUnavailable` is now event 1101 in category `TeamPulse.Persistence`, and its event
    name is unchanged.
  - **BuildingBlocks** now holds `PasswordHashing`, `SigningOptions` and its validator,
    `TokenIssuer` (which returns `IssuedToken`; Identity maps it to `SessionResponse`) and
    `ClientAddress`, registered with `AddTeamPulseTokenIssuing()`.
  - **Tests:** the unit tests of the moved code moved to `TeamPulse.BuildingBlocks.Tests`.
- **`TeamPulseAuthMiddleware` (D19).** It runs after JwtBearer and before authorization, in every
  service.
  - **What it does:** it stores the `CallerContext` as a request feature, which endpoint binding
    reads. It adds `callerId`, `callerRole` and `callerTeamId` to every log entry written during
    the request, and tags the span with `enduser.id` and `enduser.role`.
  - **Why the claims check stayed in JwtBearer:** the fallback policy re-runs JwtBearer, which
    would restore a principal that the middleware had rejected. Anonymous endpoints would also
    start refusing requests that carry a stale token.
- **C# conventions.** These are now in CLAUDE.md.
  - **Documentation:** an XML `<summary>` on every type and member, plus `<param>`, `<returns>` and
    `<exception>` on public and protected production methods. `GenerateDocumentationFile` makes a
    missing public comment a build error (CS1591).
  - **Layout:** `#region` blocks in a fixed order, and one top-level type per file.
- **Flaky test found.** `TelemetryTests.The_request_span_carries_the_correlation_id_tag` read the
  exported spans as soon as the response arrived. The server span ends when the pipeline finishes,
  which can be after that. This was the unidentified intermittent BuildingBlocks failure noted in
  R15. The test now waits up to 5 seconds for the span.
