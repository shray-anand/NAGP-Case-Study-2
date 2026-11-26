---

description: "Task list for the Platform Foundation slice"
---

# Tasks: Platform Foundation

**Input**: design documents in `specs/001-platform-foundation/`: [plan.md](plan.md),
[spec.md](spec.md), [research.md](research.md), [data-model.md](data-model.md),
[contracts/](contracts/) and [quickstart.md](quickstart.md).

**Tests**: included, because the spec requires them (FR-035, FR-036, FR-037, SC-004). Within each
story, the test tasks come first and should fail until the implementation tasks land.

**Organization**: tasks are grouped by user story, so each story can be built and checked on its
own. Versions come from research R1. Do not repeat them in code comments; pin them only in
`Directory.Packages.props`, `package.json` and the image tags.

## Format: `[ID] [P?] [Story] Description`

- **[P]**: can run in parallel (different files, no dependency on an unfinished task)
- **[Story]**: the user story the task belongs to (US1–US5 in spec.md)

## Path conventions

The repository layout is in [plan.md](plan.md) under Project Structure (system design D12,
revised 2026-11-25 to separate backend, frontend, infrastructure and docs at the top level):
- **Backend (.NET):** `backend/` holds the solution, the props files and `global.json`, plus
  `backend/building-blocks/` and `backend/services/<service>/`. Run `dotnet` commands from
  `backend/`.
- **Frontend:** `frontend/web/` and `frontend/ui-components/`
- **Local infrastructure:** `infra/local/`
- **Contracts:** `contracts/`
- **Repository root:** the npm workspaces, `tsconfig.base.json`, `compose.yaml` and the shared
  dotfiles

**Docker on this machine runs inside WSL (Ubuntu-24.04).** Run every `docker` command as
`wsl -d Ubuntu-24.04 -- docker …` from the repository folder, or from a WSL shell in
`/mnt/c/Playground/NAGP/case-study-1`.

---

## Phase 1: Setup (shared infrastructure)

**Purpose**: create the root files that set each toolchain and version once (FR-038, R14).

- [X] T001 Create the .NET files in `backend/`:
  - `TeamPulse.slnx`, with no projects yet.
  - `Directory.Build.props`: `net10.0`, nullable, implicit usings, `TreatWarningsAsErrors`,
    analyzers.
  - `Directory.Packages.props`: central package management, with every NuGet pin from research
    R1.
  - `global.json`: SDK `10.0.400`, `rollForward: latestFeature`,
    `test.runner: Microsoft.Testing.Platform`.
- [X] T002 [P] Create the npm workspace root:
  - `package.json`: private; workspaces `frontend/web`, `frontend/ui-components`,
    `infra/local/event-dispatcher` and `infra/local/smoke`; `engines.node` `>=26.13.1 <27`; shared dev
    dependency pins (`typescript` 6.0.3, `vitest` 5.1.0) from research R1.
  - `.nvmrc` (`26`).
  - `tsconfig.base.json`: strict, `erasableSyntaxOnly`, `verbatimModuleSyntax`,
    `allowImportingTsExtensions`, `noEmit`.
- [X] T003 [P] Create `.editorconfig` (LF, UTF-8, 4 spaces for C#, 2 for TS, Svelte, JSON and
  YAML) and a `.dockerignore` that excludes `**/bin`, `**/obj`, `**/node_modules`, `.git`,
  `**/.svelte-kit`, `**/build`, `**/dist` and `**/www`. Extend `.gitignore` with those build
  outputs.
- [X] T004 [P] Create `.env.example`. It names every setting in `data-model.md` §9
  `ConfigurationSetting.name`:
  - non-secret defaults for `GATEWAY_PORT`, `GRAFANA_PORT` and `LOG_LEVEL`
  - the generated secrets only as comments saying they are created automatically

---

## Phase 2: Foundational (blocking prerequisites)

**Purpose**: skeletons that every story builds on:
- the shared library entry point
- the six services
- the UI workspaces
- the dispatcher process

**⚠️ CRITICAL**: no user story can start until this phase is complete.

- [X] T005 Create the `backend/building-blocks/TeamPulse.BuildingBlocks/` class library (framework
  reference `Microsoft.AspNetCore.App`) with:
  - `TeamPulseServiceDescriptor.cs`: the service's `Name`, plus a `PathPrefix` that is null for
    services with no public API.
  - `TeamPulseDefaults.cs`:
    - `AddTeamPulseDefaults(this WebApplicationBuilder, TeamPulseServiceDescriptor)` and
      `UseTeamPulseDefaults(this WebApplication)`.
    - It maps an anonymous `GET /health` liveness check (`data-model.md` §11 `Health`) with
      `MapHealthChecks`, not `MapGet`, so it stays out of the generated OpenAPI document
      (contracts have `paths: {}`).
    - It clears the default configuration sources except environment variables, so services
      have no `appsettings.json`.
- [X] T006 [P] Create the `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/` library.
  - **References:** BuildingBlocks, `Microsoft.AspNetCore.Mvc.Testing`,
    `xunit.v3.extensibility.core` and `xunit.v3.assert`, pinned to the `xunit.v3` release in
    `Directory.Packages.props`. It must not reference `xunit.v3` itself, which would make it an
    executable test project.
  - **Contents:** `RepositoryPaths.cs`, which finds the repository root by walking up to the
    folder that holds `backend/TeamPulse.slnx`.
- [X] T007 [P] Create the `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/` xUnit v3 project
  with `HealthTests.cs`: `GET /health` returns 200 with no token, on a minimal test host.
- [X] T008 [P] Create the Identity service skeleton:
  - `backend/services/identity/TeamPulse.Identity.Api/Program.cs` calls the defaults with
    `("identity", "/api/identity")` and ends with `public partial class Program;`.
  - `backend/services/identity/TeamPulse.Identity.Tests/` is an xUnit v3 project referencing the
    API and BuildingBlocks.Testing, with `HealthTests.cs`: a `WebApplicationFactory<Program>`
    `GET /health` returns 200. Every test project needs at least one test, because
    Microsoft.Testing.Platform fails a run that finds none.
  - T009–T013 follow this same shape, including `HealthTests.cs`.
- [X] T009 [P] Create the Habit service skeleton in `backend/services/habit/TeamPulse.Habit.Api/`
  and `backend/services/habit/TeamPulse.Habit.Tests/`, with prefix `/api/habits`.
- [X] T010 [P] Create the Event Tracking service skeleton in
  `backend/services/tracking/TeamPulse.Tracking.Api/` and
  `backend/services/tracking/TeamPulse.Tracking.Tests/`, with prefix `/api/tracking`.
- [X] T011 [P] Create the Challenge service skeleton in
  `backend/services/challenge/TeamPulse.Challenge.Api/` and
  `backend/services/challenge/TeamPulse.Challenge.Tests/`, with prefix `/api/challenges`.
- [X] T012 [P] Create the Insight service skeleton in
  `backend/services/insight/TeamPulse.Insight.Api/` and
  `backend/services/insight/TeamPulse.Insight.Tests/`, with prefix `/api/insights`.
- [X] T013 [P] Create the Notification service skeleton in
  `backend/services/notification/TeamPulse.Notification.Worker/` (name `notification`, no prefix;
  research R17) and `backend/services/notification/TeamPulse.Notification.Tests/`.
- [X] T014 Add one Dockerfile per service folder, in `backend/services/{identity,habit,tracking,
  challenge,insight,notification}/Dockerfile`, following research R15:
  - build context is `backend/`, with a `backend/.dockerignore`
  - build stage `sdk:10.0.404-alpine3.24`, runtime stage `aspnet:10.0.15-alpine3.24`
  - runs as `$APP_UID` on port 8080
  - `HEALTHCHECK` with `wget -qO- http://localhost:8080/health`
- [X] T015 Add every .NET project to `backend/TeamPulse.slnx` and confirm that `dotnet build`
  and `dotnet test` pass from `backend/`.
- [X] T016 [P] Scaffold the Stencil library `@teampulse/ui-components` in `frontend/ui-components/`:
  - `package.json` with `@stencil/core` 4.45.2.
  - `stencil.config.ts`, with the `dist-custom-elements` output target
    (`customElementsExportBehavior: 'bundle'`) and a `www` output for the preview (research
    R13).
  - `tsconfig.json`.
- [X] T017 [P] Scaffold the SvelteKit app `@teampulse/web` in `frontend/web/`:
  - `package.json` with the kit, svelte, vite, adapter and `svelte-check` pins.
  - `vite.config.ts` with `sveltekit({ adapter: adapter({ fallback: '200.html' }) })`. Don't
    create `svelte.config.js`.
  - `src/app.html`.
  - `src/routes/+layout.ts` with `export const ssr = false`.
  - A placeholder `src/routes/+page.svelte`.
  - `npm run build` writes to `frontend/web/build/`.
- [X] T018 [P] Create the event-dispatcher skeleton in `infra/local/event-dispatcher/`:
  - `package.json` (`@teampulse/event-dispatcher`).
  - `src/server.ts`: `node:http` on port 8080, with only `GET /health` returning
    `{"status":"ok"}`.
  - `src/log.ts`: a JSON stdout logger writing `data-model.md` §4 `LogEntry.timestamp`,
    `.level`, `.service` (`event-dispatcher`), `.category` (the module, such as `routing`),
    `.message`, and `.eventName` and `.correlationId` when given.
  - `Dockerfile`: `node:26.13.1-alpine`, runs `node src/server.ts` through type stripping, with a
    `wget` healthcheck.
- [X] T019 Run `npm install` at the root to create `package-lock.json`. Confirm that
  `npm run build -w @teampulse/ui-components` and `npm run build -w @teampulse/web` succeed.

**Checkpoint**: the .NET solution, both UI workspaces and the dispatcher all build. Every
service answers `/health`.

---

## Phase 3: User Story 1 - Start the whole platform with one command (Priority: P1) 🎯 MVP

**Goal**: a clean checkout plus `docker compose up -d --wait` brings up:
- the gateway serving the app shell
- the six services
- every stand-in
- generated secrets

**Independent Test**: on a clean checkout, `docker compose up -d --wait` exits with 0, and
`docker compose run --rm smoke` passes. Opening `http://localhost:8080` shows the app.

### Tests for User Story 1

- [X] T020 [P] [US1] Create the smoke-check workspace in `infra/local/smoke/`:
  - `package.json` (`@teampulse/smoke`).
  - `Dockerfile`: `node:26.13.1-alpine` plus the PostgreSQL 18 client from `apk`.
  - `src/main.ts`: subcommands `all` (the default), `health`, `gateway`, `db-isolation`,
    `api`, `correlation` and `dispatcher`. It prints `PASS`/`FAIL`/`SKIP` per check and exits non-zero
    on any failure.
  - Checks register themselves. `all` runs only the checks that exist, and a subcommand whose
    check doesn't exist yet prints `SKIP`. The `api`, `correlation` and `dispatcher` checks
    arrive in T048, T050 and T070.
- [X] T021 [P] [US1] Implement `infra/local/smoke/src/checks/health.ts`. It probes every component in
  `data-model.md` §11 `Health`, including the endpoints of the images without a healthcheck
  (`otel-collector:13133`, `jaeger:16686`, `loki:3100/ready`), and retries for up to 180 seconds.
- [X] T022 [P] [US1] Implement `infra/local/smoke/src/checks/gateway.ts`, checking that:
  - `/` returns the shell
  - `/does-not-exist` returns the SPA fallback with 200
  - `/api/unknown` returns 404 `application/problem+json` with `correlationId`
    (`data-model.md` §3 `StandardError.correlationId`)
- [X] T023 [P] [US1] Implement `infra/local/smoke/src/checks/db-isolation.ts` using
  `/run/secrets/teampulse/habit_db_password`, from the `secrets-postgres` volume mounted
  read-only. `psql` as `habit_svc` into `habit` must succeed, and into `identity` must fail with
  `permission denied` (FR-003).

### Implementation for User Story 1

- [X] T024 [US1] Create `infra/local/secrets-init/Dockerfile` (`alpine:3.24.4` plus `openssl`) and
  `infra/local/secrets-init/secrets-init.sh`, following research R7 and `data-model.md` §10
  `LocalSecretSet`:
  - **Generation:** writes `/master/.staging-<random>/` and renames it to `/master/current/`
    in one step, or reuses `current/` if it exists. Deletes stale `.staging-*` folders.
  - **Contents:** passwords are 32 random bytes, base64url-encoded. The JWT key pair is RSA
    2048 PEM. Files are mode `0444`.
  - **Distribution:** copies each consumer's files into `/out/<consumer>/`.
  - **Done:** writes `/run/teampulse/done`, then sleeps.
  - **Logs:** `generated new local secret set` or `reusing existing local secret set`. It never
    logs a value.
- [X] T025 [P] [US1] Create `infra/local/postgres/init/01-service-databases.sh`. It creates the
  `identity`, `habit`, `tracking` and `challenge` databases, plus owner users `<service>_svc`
  whose passwords come from `/run/secrets/teampulse/<service>_db_password`. It runs
  `REVOKE CONNECT ON DATABASE … FROM PUBLIC` and grants `CONNECT` only to the owner.
- [X] T026 [P] [US1] Create the gateway, following `contracts/gateway-routing.md` (routes and
  the parts of its Behaviour section that don't involve correlation or tracing, which are
  T052):
  - **`infra/local/gateway/nginx.conf`:**
    - `resolver 127.0.0.11`, with variable `proxy_pass` for the five prefixes and the path
      forwarded unchanged
    - `location /healthz`
    - `try_files $uri $uri/ /200.html`
    - asset caching
    - `error_page` 404/502/504 mapped to problem JSON, with 502/504 turned into 503
  - **`infra/local/gateway/errors/`:** the problem+json bodies, with `data-model.md` §3
    `StandardError.type`, `.title`, `.status` and `.correlationId`. `.correlationId` is
    `$request_id` until T052.
  - **503 check:** the smoke container can't stop services, so it can't check the 503
    response. CI automates it (T071), and quickstart.md step 5 covers it by hand.
  - **`infra/local/gateway/Dockerfile`:** a multi-stage build. A `node:26.13.1-alpine` stage builds
    `@teampulse/ui-components` and `@teampulse/web`, and an `nginx:1.30.8-alpine-otel` stage
    serves `frontend/web/build`.
- [X] T027 [P] [US1] Create `infra/local/otel-collector/config.yaml`:
  - receiver: `otlp` (gRPC 4317, HTTP 4318)
  - processors: `memory_limiter`, `batch`
  - exporters: `otlp` to `jaeger:4317`, and `otlphttp` to `http://loki:3100/otlp`
  - extension: `health_check` on 13133

  Create `infra/local/loki/config.yaml`: single binary, filesystem storage, structured metadata
  allowed.
- [X] T028 [P] [US1] Create `infra/local/grafana/provisioning/datasources/datasources.yaml` with a
  Loki datasource (uid `loki`) and a Jaeger datasource (uid `jaeger`). Grafana runs with
  anonymous access as `Editor`, because Explore needs Editor rights. This is safe only
  because Grafana is bound to loopback (FR-006). The links between them are added in T054.
- [X] T029 [US1] Create `compose.yaml` with the 17 entries from plan.md (16 services plus
  `smoke`):
  - **Images:** every image pinned per research R1.
  - **Volumes:** `secrets-master`, `secrets-postgres`, `secrets-identity`, `secrets-habit`,
    `secrets-tracking`, `secrets-challenge`, `secrets-insight`, `pgdata`, `dynamodb-data`,
    `loki-data`. Each consumer mounts its own secrets volume read-only at
    `/run/secrets/teampulse`.
  - **Startup:** `depends_on: secrets-init: service_healthy` for postgres and the services.
    The gateway gets `depends_on: otel-collector: service_started`, because nginx resolves its
    syslog target when it loads its configuration (T052).
  - **Healthchecks:** per research R9.
  - **Memory:** `deploy.resources.limits.memory` per research R16.
  - **Ports:** only `127.0.0.1:${GATEWAY_PORT:-8080}:80` and
    `127.0.0.1:${GRAFANA_PORT:-3000}:3000` are published (FR-006).
  - **postgres:** `POSTGRES_PASSWORD_FILE` and the init folder mounted.
  - **dynamodb-local:** override the command to
    `-jar DynamoDBLocal.jar -sharedDb -dbPath /home/dynamodblocal/data`, with `dynamodb-data`
    mounted there and writable by the image's user. The image's default is in-memory, which
    would lose data on restart (FR-007).
  - **grafana:** `GF_AUTH_ANONYMOUS_ENABLED=true` and `GF_AUTH_ANONYMOUS_ORG_ROLE=Editor`.
  - **smoke:** in the `tools` profile, with `secrets-postgres` mounted read-only.
- [X] T030 [US1] Run `docker compose up -d --wait` and `docker compose run --rm smoke` in WSL,
  and fix any failures.
  - **Confirm:** `http://localhost:8080` opens in a Windows browser through WSL port
    forwarding, and stop, start and `down -v` behave as quickstart.md step 8 describes.
  - **Persistence (FR-007):** run quickstart.md step 8's persistence check: create a table in
    the `habit` database and a DynamoDB Local table, run `docker compose down` and
    `up -d --wait`, and confirm both still exist.
  - **Verify the unconfirmed facts from research R1 and R9:** the `node:26.13.1-alpine` tag,
    `curl` in DynamoDB Local, and the ElasticMQ `ListQueues` probe. Record any fallback used in
    research.md.
- [X] T031 [US1] Write the setup section of `README.md` (FR-008):
  - **Prerequisites:** Docker Desktop, or Docker Engine in WSL (run `docker compose` from a WSL
    shell in the repository folder), and 4 GB of memory. Keep the README generic: no
    machine-specific distro names. Those go in CLAUDE.md (T076).
  - **Commands:** start, stop and reset.
  - **Local addresses:** app `:8080`, Grafana `:3000`.
  - **Troubleshooting:**
    - port already in use, with the `GATEWAY_PORT` override
    - Docker not running
    - the gateway exits when started while `otel-collector` is stopped; start the collector
      first (T052)

**Checkpoint**: US1 is complete. The platform starts with one command, and the smoke `health`,
`gateway` and `db-isolation` checks pass.

---

## Phase 4: User Story 2 - Every service gets the same secure, observable behaviour (Priority: P2)

**Goal**: BuildingBlocks provides:
- token validation with role policies
- the standard error format
- correlation IDs
- JSON logs with `auth_failed`
- fail-fast configuration
- the OpenAPI document

All six services get these through `AddTeamPulseDefaults`.

**Independent Test**: `dotnet test` passes, covering every token-rejection reason, role policy,
error, correlation and configuration case, plus each service's conformance and contract tests.

### Tests for User Story 2

- [X] T032 [P] [US2] Create `backend/building-blocks/TeamPulse.BuildingBlocks.Testing/TestTokens.cs`:
  - It generates an RSA 2048 key pair per run.
  - It builds valid tokens and one token per defect:
    - **Unparseable:** a garbage string, giving `malformed`.
    - **Timing:** expired 90 s ago (outside the 60 s tolerance), expired 30 s ago (inside it,
      so accepted), and `nbf` 120 s in the future. The ±30 s margins keep slow CI runs from
      flaking.
    - **Issuer and audience:** wrong `iss`, wrong `aud`.
    - **Signature and algorithm:** a tampered signature; `alg: none`; HS256 signed with the
      public key bytes; a different asymmetric algorithm (RS512, signed with the test key).
    - **Claims:** missing `sub`, missing `role`, missing `team_id`, and a manager without
      `managed_team_id`.
  - These follow `data-model.md` §1 `AccessTokenClaims` (`sub`, `role`, `team_id`,
    `managed_team_id`, `iss`, `aud`, `exp`, `nbf`, header `alg`).
  - **Expected `reason` per defect** (§1 rejection reasons):
    - garbage string: `malformed`
    - expired: `expired`
    - future `nbf`: `not_yet_valid`
    - wrong `iss`: `invalid_issuer`
    - wrong `aud`: `invalid_audience`
    - tampered signature: `invalid_signature`
    - `alg: none`, HS256 or RS512: `invalid_algorithm` (T041 reads the header first)
    - any missing claim: `missing_claim`
- [X] T033 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Authentication/TokenValidationTests.cs`.
  - **Rejections:** each defect from T032 returns 401 `application/problem+json` and produces
    exactly one `auth_failed` log entry with the matching `reason` (`data-model.md` §1 rejection
    reasons; SC-004).
  - **Missing token:** gives `missing_token`.
  - **Valid token:** proceeds, and `CallerContext` exposes `UserId`, `Role`, `TeamId` and
    `ManagedTeamId`.
  - **Log content:** no log entry contains the token.
- [X] T034 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Authentication/AuthorizationPolicyTests.cs`:
  - the `employee`, `manager` and `admin` policies allow the matching role and return 403
    otherwise
  - an endpoint not marked public rejects anonymous calls (fallback policy)
  - an endpoint marked public allows them
- [X] T035 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Errors/ErrorHandlingTests.cs`:
  - an unhandled exception returns 500 with no stack trace or message in the body, and logs one
    `unhandled_exception`
  - an unmatched route returns 404
  - every error body has `data-model.md` §3 `StandardError.type`, `.title`, `.status` and
    `.correlationId`, with `.correlationId` equal to the `X-Correlation-ID` header
- [X] T036 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Correlation/CorrelationTests.cs`, checking
  `data-model.md` §2 `CorrelationContext.correlationId`:
  - a valid inbound ID is kept
  - a malformed or 65-character ID is replaced with 32 lowercase hex characters
  - the response carries exactly one header
  - an `HttpClient` from `IHttpClientFactory` forwards the ID
- [X] T037 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Logging/JsonFormatterTests.cs`:
  - each line is one JSON object with `data-model.md` §4 `LogEntry.timestamp`, `.level`,
    `.service`, `.category` and `.message`
  - an entry written inside a request has `.correlationId`, and an entry written inside an
    active `Activity` has `.traceId` and `.spanId`
  - a startup entry outside any request has neither, and is still valid
  - `.eventName` comes from `EventId.Name`
  - no `Authorization` header value or request body appears
- [X] T038 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Configuration/StartupValidationTests.cs`:
  - a missing `Auth__Issuer`, `Auth__Audience` or `Auth__PublicKeyPem`, a non-RSA key, or a key
    under 2048 bits fails startup
  - the message names the setting and never contains its value (`data-model.md` §9
    `ConfigurationSetting`; FR-021)
- [X] T039 [P] [US2] Create `TeamPulse.BuildingBlocks.Testing/OpenApiContractComparer.cs` and
  `TeamPulse.BuildingBlocks.Testing/ServiceConformanceTests.cs` (research R6):
  - **The comparer** loads `contracts/openapi/<service>.yaml` through `Microsoft.OpenApi` with
    `AddYamlReader()`, and compares it with the served `<prefix>/openapi/v1.json`: path set,
    operations, response codes and security.
  - **`ServiceConformanceTests<TProgram>`** checks that:
    - `/health` returns 200 with no token
    - `<prefix>/does-not-exist` returns 404 problem details
    - every response has `X-Correlation-ID`
    - the API document matches the contract
    - a missing `Auth__PublicKeyPem` fails startup

    It has a variant for Notification that leaves out the API-document check, the prefix-404
    check and the missing-`Auth__PublicKeyPem` check, because Notification has no public API
    and no Auth settings.
  - **`TeamPulseFactory<TProgram>`:** a `WebApplicationFactory` that injects test Auth settings
    (issuer, audience and the public key from `TestTokens`). Every service test uses it.

### Implementation for User Story 2

- [X] T040 [P] [US2] Create the configuration code in
  `backend/building-blocks/TeamPulse.BuildingBlocks/Configuration/`:
  - `AuthOptions.cs`: binds the `data-model.md` §9 `ConfigurationSetting.name` values
    `Auth__Issuer`, `Auth__Audience` and `Auth__PublicKeyPem`, each with
    `ConfigurationSetting.required` = yes. Data annotations plus a validator check that the
    PEM is RSA ≥ 2048. It uses `ValidateOnStart`, and its messages carry the setting name only.
  - Switch the `HealthTests.cs` from T008–T012 to `TeamPulseFactory` (T039), because the
    public services now refuse to start without Auth settings.
  - `ConfigurationSetup.cs`: environment variables, plus an optional key-per-file provider for
    `/run/secrets/teampulse` (research R7).
- [X] T041 [US2] Create the authentication code in
  `backend/building-blocks/TeamPulse.BuildingBlocks/Authentication/`, following research R3 and
  `data-model.md` §1 `AccessTokenClaims`:
  - **`JwtSetup.cs`:** `MapInboundClaims=false`, `RoleClaimType="role"`,
    `ValidAlgorithms=[RS256]` for header `alg`, issuer and audience validation of
    `AccessTokenClaims.iss` and `.aud`, lifetime validation of `.exp` and `.nbf` with
    `ClockSkew=60s`, and required signed tokens and expiry.
  - **`RequiredClaims.cs`:** an `OnTokenValidated` check for `AccessTokenClaims.sub`, `.role`
    (one of the three values), `.team_id`, and `.managed_team_id` when the role is manager.
  - **`Policies.cs`:** the `employee`, `manager` and `admin` policies, and the fallback policy.
  - **`CallerContext.cs`:** reads `AccessTokenClaims.sub`, `.role`, `.team_id` and
    `.managed_team_id`.
  - **`AuthFailureLogging.cs`:** logs one `auth_failed` in `OnChallenge`. It maps the failure
    to exactly one value from the §1 rejection-reason table (`missing_token`, `malformed`,
    `invalid_algorithm`, `invalid_signature`, `invalid_issuer`, `invalid_audience`, `expired`,
    `not_yet_valid`, `missing_claim`).
    It reads the token header first: if the header parses and `alg` isn't `RS256`, the reason
    is `invalid_algorithm`. This check is needed because JwtBearer itself reports `none` and
    HS256 as signature or key failures.
- [X] T042 [P] [US2] Create `backend/building-blocks/TeamPulse.BuildingBlocks/Errors/ProblemDetailsSetup.cs`
  (research R4). It sets up `AddProblemDetails` with a `CustomizeProblemDetails` that ensures
  `data-model.md` §3 `StandardError.type`, `.title`, `.status` and `.correlationId` are always
  present, adds `.traceId`, and strips anything internal from `.detail`. It also sets up the
  exception handler and status-code pages, and logs `unhandled_exception`.
- [X] T043 [P] [US2] Create `backend/building-blocks/TeamPulse.BuildingBlocks/Correlation/CorrelationMiddleware.cs`
  and `Correlation/CorrelationHandler.cs` (research R5). The format comes from `data-model.md` §2
  `CorrelationContext.correlationId`. They handle the logging scope, whose key is exactly `correlationId` because Loki queries
  depend on that name, the `Activity` tag, the
  response header, and registration through `ConfigureHttpClientDefaults`.
- [X] T044 [P] [US2] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks/Logging/TeamPulseJsonFormatter.cs` and
  `Logging/LoggingSetup.cs` (research R2).
  - **Fields:** the formatter writes `data-model.md` §4 `LogEntry.timestamp`, `.level`,
    `.service`, `.category`, `.message` and `.exception`, plus `.correlationId`, `.traceId`,
    `.spanId` and `.eventName` when present. All fields are flat, with no nested scopes array.
  - **Level:** `Logging__LogLevel__Default` sets the log level.
- [X] T045 [P] [US2] Create `backend/building-blocks/TeamPulse.BuildingBlocks/OpenApi/OpenApiSetup.cs`.
  It maps the document at `<prefix>/openapi/v1.json` with anonymous access, and a transformer
  adds the `bearerAuth` scheme to match `contracts/openapi/*.yaml`.
- [X] T046 [US2] Wire T040–T045 into `backend/building-blocks/TeamPulse.BuildingBlocks/TeamPulseDefaults.cs`:
  - **Middleware order:** correlation, exception handler, status-code pages, authentication,
    authorization.
  - **Endpoints:** endpoints go on a route group under `PathPrefix`. `/health` and the OpenAPI
    document are anonymous.
  - **No prefix:** when `PathPrefix` is null (Notification), skip auth, OpenAPI and the group.
- [X] T047 [P] [US2] Add a conformance class subclassing T039's base in each service test
  project:
  - `backend/services/identity/TeamPulse.Identity.Tests/ConformanceTests.cs`
  - `backend/services/habit/TeamPulse.Habit.Tests/ConformanceTests.cs`
  - `backend/services/tracking/TeamPulse.Tracking.Tests/ConformanceTests.cs`
  - `backend/services/challenge/TeamPulse.Challenge.Tests/ConformanceTests.cs`
  - `backend/services/insight/TeamPulse.Insight.Tests/ConformanceTests.cs`
  - `backend/services/notification/TeamPulse.Notification.Tests/ConformanceTests.cs`, which uses the
    variant without the API checks
- [X] T048 [US2] Update `compose.yaml` and the smoke check:
  - **`compose.yaml`:** set `Auth__Issuer=teampulse-identity` and
    `Auth__Audience=teampulse-api` on the five public services, and
    `Logging__LogLevel__Default=${LOG_LEVEL:-Information}` on all six.
  - **`infra/local/smoke/src/checks/api.ts`:** checks that each `/api/<prefix>/openapi/v1.json`
    returns 200 through the gateway.
  - **Verify:** quickstart.md step 9 (fail-fast configuration).

**Checkpoint**: US2 is complete. All BuildingBlocks and service tests pass, and the smoke `api`
check passes.

---

## Phase 5: User Story 3 - Follow one request through the system (Priority: P3)

**Goal**: any response's correlation ID finds the gateway and service log entries in Grafana,
along with a linked Jaeger trace.

**Independent Test**: quickstart.md steps 4 and 6–7, and the smoke `correlation` check.

### Tests for User Story 3

- [X] T049 [P] [US3] Create
  `backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Telemetry/TelemetryTests.cs`:
  - with no `OTEL_EXPORTER_OTLP_ENDPOINT`, no exporter is registered and requests still succeed
  - with an unreachable endpoint, requests still succeed (FR-018)
  - the request `Activity` carries the `correlation.id` tag
  - the exported OTLP log record has an attribute named exactly `correlationId`
- [X] T050 [P] [US3] Implement `infra/local/smoke/src/checks/correlation.ts`, checking that through
  the gateway (`data-model.md` §2 `CorrelationContext.correlationId`):
  - a valid `X-Correlation-ID` is echoed
  - `bad id!` is replaced by 32 hex characters
  - there is exactly one header, including on the gateway's own 404

### Implementation for User Story 3

- [X] T051 [P] [US3] Create `backend/building-blocks/TeamPulse.BuildingBlocks/Telemetry/TelemetrySetup.cs`
  (research R11) and call it from `TeamPulseDefaults.cs`:
  - **Tracing:** OpenTelemetry tracing with the ASP.NET Core instrumentation (excluding
    `/health`) and the HttpClient instrumentation. It propagates `data-model.md` §2
    `CorrelationContext.traceparent`.
  - **Logging:** the logging provider with scopes included.
  - **Export:** the OTLP exporter only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set.
  - **Resource:** `service.name` comes from the descriptor.
- [X] T052 [US3] Extend `infra/local/gateway/nginx.conf` following `contracts/gateway-routing.md`
  (Behaviour section):
  - **Correlation:** a `map` for the correlation ID (`data-model.md` §2
    `CorrelationContext.correlationId`), forwarded upstream, with `proxy_hide_header` plus
    `add_header … always` for a single header. The error bodies use the mapped ID.
  - **Tracing:** `load_module modules/ngx_otel_module.so`, `otel_exporter` to
    `otel-collector:4317`, `otel_service_name gateway`, `otel_trace on`,
    `otel_trace_context propagate`.
  - **Access log:** an `escape=json` format with the fields from the contract, including `level`
    (`Information`), `message` (`request`), the path without the query string and
    `$otel_trace_id`. It is sent to stdout and to `syslog:server=otel-collector:54526`.
  - **Caveat:** nginx resolves the syslog host only when it loads its configuration. After the
    collector is recreated with a new address, gateway access logs stop reaching Loki until
    `docker compose restart gateway`. Note this in quickstart.md step 7. Service requests are
    unaffected (FR-018).
  - **Second caveat:** if the gateway starts or restarts while the collector is stopped, nginx
    can't resolve the syslog host and exits, which takes the app offline. Document this in
    quickstart.md step 7 and in the README troubleshooting section (T031).
- [X] T053 [US3] Extend `infra/local/otel-collector/config.yaml` with a `syslog` receiver (UDP 54526,
  rfc3164) and its operators:
  - `json_parser` on the message
  - `trace_parser` from the parsed `traceId`
  - a `resource` processor setting `service.name=gateway`
  - the receiver added to the logs pipeline
- [X] T054 [P] [US3] Extend `infra/local/grafana/provisioning/datasources/datasources.yaml`:
  - **Loki:** a derived field of label type matching `trace_id`, with an internal link to the
    Jaeger datasource using `$${__value.raw}`.
  - **Jaeger:** `tracesToLogsV2`, pointing to Loki and filtering by trace ID.
- [X] T055 [US3] Set `OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317` for all six
  services in `compose.yaml`. Then validate quickstart.md steps 6–7: the Grafana search for
  `demo-123` shows gateway and Insight entries, the trace link opens, Explore works for the
  anonymous user, and stopping the collector causes no failed requests.

**Checkpoint**: US3 is complete. One request can be followed end to end in Grafana.

---

## Phase 6: User Story 4 - Shared look and feel from one component library (Priority: P4)

**Goal**:
- the tokens are defined once in the library
- `tp-progress-ring` and its preview exist
- the app shell uses the tokens and registers the library
- the build is static

**Independent Test**: `npm test -w @teampulse/ui-components -w @teampulse/web` passes, and
quickstart.md steps 3 and 12 pass.

### Tests for User Story 4

- [X] T056 [P] [US4] Create `frontend/ui-components/src/tokens/contrast.test.ts` (Vitest). It parses
  `tokens.css` and checks every pair in the `data-model.md` §8 `DesignToken` contrast-pair table
  against its minimum: 4.5:1 for text tokens, 3:1 for graphic tokens (FR-034, SC-009). It also
  fails if a colour token in `tokens.css` has no role in the §8 token-role table.
- [X] T057 [P] [US4] Create
  `frontend/ui-components/src/components/tp-progress-ring/tp-progress-ring.spec.tsx`
  (`@stencil/vitest`), following `contracts/ui-components.md`:
  - **Value:** clamped to 0–100, `NaN` becomes 0, and `aria-valuenow` is the rounded value.
  - **ARIA:** `role="progressbar"`, `aria-valuemin`, `aria-valuemax` and `aria-label` are set
    from `label`.
  - **Visuals:** the visible percentage text renders, the SVG has `aria-hidden`, and the
    `sm`, `md` and `lg` sizes each render.
- [X] T058 [P] [US4] Create the app tests in `frontend/web/src/tests/`. They use Vitest with `jsdom`
  and `@testing-library/svelte`, configured in `frontend/web/vite.config.ts`:
  - `layout.test.ts`: the header, navigation area and main region render, and `+error.svelte`
    shows the not-found message.
  - `token-usage.test.ts`: research R13. Scans `frontend/web/src/**/*.{svelte,css}` for colour
    literals, and for length literals in spacing, font size, radius and shadow properties
    (FR-031).
  - `components-registered.test.ts`: after the `init` hook runs,
    `customElements.get('tp-progress-ring')` is defined.

### Implementation for User Story 4

- [X] T059 [US4] Create `frontend/ui-components/src/tokens/tokens.css` with every token named in
  `data-model.md` §8 `DesignToken.name` (the full token table: colour, font, space, size,
  radius and elevation). Export it as `./tokens.css` in
  `frontend/ui-components/package.json` and copy it to the build output.
- [X] T060 [US4] Create
  `frontend/ui-components/src/components/tp-progress-ring/tp-progress-ring.tsx` and
  `tp-progress-ring.css`, with the properties and accessibility from
  `contracts/ui-components.md`. The styles use tokens only, including the `--tp-size-ring-*`
  tokens for the diameter and stroke width.
- [X] T061 [P] [US4] Create `frontend/ui-components/src/svelte-elements.d.ts` (`svelteHTML`
  IntrinsicElements typing for `tp-progress-ring`). Set the `package.json` `exports` for the
  package root (`defineCustomElements`), `./components/*`, `./tokens.css` and the type
  declarations.
- [X] T062 [P] [US4] Create the preview page `frontend/ui-components/src/index.html`. It links
  `tokens.css` and shows `tp-progress-ring` at 0, 35, 100 and 150 in all three sizes. It is
  served by `npm run start`, with `devServer: { address: '127.0.0.1', port: 3333 }` in
  `stencil.config.ts`, so it is reachable only from the local machine (FR-006).
- [X] T063 [US4] Build the app shell in `frontend/web/src/`, using runes only (`$props`,
  `{@render children()}`):
  - **`routes/+layout.svelte`:** imports `@teampulse/ui-components/tokens.css`, and has a
    header with the product name, a navigation area and a main region. All styles use tokens.
  - **`routes/+page.svelte`:** the landing page.
  - **`routes/+error.svelte`:** the not-found page.
  - **`hooks.client.ts`:** an `init` that calls `defineCustomElements()`.
  - **`app.d.ts`:** references the library's Svelte typings.
- [X] T064 [US4] Rebuild the gateway image (`docker compose up -d --build gateway`) and validate
  quickstart.md steps 3 and 12: one token edit shows in both the app and the preview.

**Checkpoint**: US4 is complete. The library and app tests pass, and the shell renders with the
tokens.

---

## Phase 7: User Story 5 - The local event bus accepts events in the cloud format (Priority: P5)

**Goal**: the dispatcher validates `PutEvents` batches, loads and validates `routing.json`, and
logs routing outcomes without payloads.

**Independent Test**: `npm test -w @teampulse/event-dispatcher` and
`docker compose run --rm smoke dispatcher` pass.

### Tests for User Story 5

- [X] T065 [P] [US5] Create `infra/local/event-dispatcher/test/routing.test.ts` (`node:test`), checking
  `data-model.md` §6 `RoutingRule.name`, `.source`, `.detailType` and `.targets`:
  - the shipped `contracts/events/routing.json` loads
  - schema violations and duplicate rule names are rejected, with messages listing the problems
  - matching compares only `Source` and `DetailType`
  - a sample envelope validates against `contracts/events/envelope.schema.json`. Envelopes
    with no `eventId`, with a malformed `correlationId`, or with an extra top-level field are
    rejected (`data-model.md` §5 `EventEnvelope`).
- [X] T066 [P] [US5] Create `infra/local/event-dispatcher/test/put-events.test.ts` (`node:test`),
  following `contracts/event-dispatcher-putevents.md` and `data-model.md` §7
  `PublishEntry.Source`, `.DetailType`, `.Detail`, `.EventBusName` and the entry size:
  - **Request-level errors:** 0 or 11 entries give `ValidationException`, a non-JSON body gives
    `SerializationException`, and an unknown target gives `UnknownOperationException`.
  - **Entry errors:** `InvalidArgument`, `MalformedDetail` and `EntryTooLarge`.
  - **Results:** keep the request order, accepted entries get a UUID `EventId`, and
    `FailedEntryCount` is correct.
  - **Logs:**
    - `event_routed` and `event_unrouted` carry `envelopeEventId` (from `data-model.md` §5
      `EventEnvelope.eventId`), and `correlationId` when the detail has one.
    - `event_rejected` carries `errorCode`, `source` and `detailType` (§4).
    - No entry contains `data`.

### Implementation for User Story 5

- [X] T067 [US5] Create `infra/local/event-dispatcher/src/routing.ts`. It reads `ROUTING_FILE`
  (default `/app/contracts/events/routing.json`) and validates it with `ajv` (draft 2020-12)
  against `routing.schema.json`, which encodes `data-model.md` §6 `RoutingRule.name`, `.source`,
  `.detailType` and `.targets`.
  - It also checks that `RoutingRule.name` values are unique, which the schema can't express.
  - It matches events on `.source` and `.detailType` only.
  - It exits non-zero with the listed violations if the file is invalid.
- [X] T068 [US5] Create `infra/local/event-dispatcher/src/put-events.ts`. It handles `POST /` with
  `X-Amz-Target: AWSEvents.PutEvents`, using the entry rules and error shapes from
  `contracts/event-dispatcher-putevents.md`. It validates each `data-model.md` §7
  `PublishEntry.Source`, `.DetailType`, `.Detail` and `.EventBusName`, and the entry size. It
  logs routing outcomes through `src/log.ts`, reading only `data-model.md` §5
  `EventEnvelope.eventId` and `.correlationId` from the detail when present, never `.data` (no
  delivery; FR-029).
- [X] T069 [US5] Wire `routing.ts` and `put-events.ts` into
  `infra/local/event-dispatcher/src/server.ts`, with `/health` turning healthy only after the routing
  file loads. Update `infra/local/event-dispatcher/Dockerfile` to copy `contracts/events/` into
  `/app/contracts/events/`.
- [X] T070 [US5] Implement `infra/local/smoke/src/checks/dispatcher.ts`. It posts a batch of 2 valid
  entries and 1 malformed entry to `http://event-dispatcher:8080/` and expects
  `FailedEntryCount: 1`, two `EventId`s and `MalformedDetail`. Then validate quickstart.md
  step 10.

**Checkpoint**: all five stories are complete and independently verified.

---

## Phase 8: Polish & cross-cutting concerns

- [X] T071 [P] Create `.github/workflows/ci.yml` (research R14) with four jobs:
  - `dotnet build` and `dotnet test`, on SDK 10.0.404
  - Node 26: `npm ci`, then `npm run lint`, `npm test` and `npm run build` across all
    workspaces
  - `docker compose up -d --wait`, `docker compose run --rm smoke`, then `docker compose down
    -v`. The same job also runs:
    - **The 503 check (FR-011):** `docker compose stop habit`, expect a 503 problem response
      from `/api/habits/openapi/v1.json`, then `docker compose start habit`.
    - **The image check (FR-025, US2-8):** no service image has `appsettings*.json` under
      `/app`, and a gitleaks `dir` scan of each exported image filesystem finds nothing.
  - a gitleaks history scan with `ghcr.io/gitleaks/gitleaks:v8.30.1` (confirm the tag first)
- [X] T072 [P] Add `lint` scripts: `svelte-check` in `frontend/web/package.json`, and
  `tsc --noEmit` in `frontend/ui-components/package.json`, `infra/local/event-dispatcher/package.json` and
  `infra/local/smoke/package.json`. Fix any findings.
- [X] T073 [P] Update `specs/001-platform-foundation/quickstart.md` prerequisites to name Docker
  Engine in WSL as a supported setup, alongside Docker Desktop.
- [X] T074 Run the secret scan from quickstart.md step 13 on the full history, and confirm it
  finds nothing (SC-006).
- [X] T075 Run every step in `specs/001-platform-foundation/quickstart.md` on a clean clone.
  - **Timing:** measure the first and later start times (SC-001).
  - **Manual checks:** include step 5 (the 503 check, also automated in CI by T071) and the
    persistence check in step 8.
  - **Memory:** check `docker stats` against the research R16 budget.
  - **Results:** record them, along with any deviations, in
    `specs/001-platform-foundation/research.md`.
- [X] T076 Update `CLAUDE.md` with the real build, test, run and single-test commands (for
  example `dotnet test --filter`, `npm test -w <workspace>`, and the
  `wsl -d Ubuntu-24.04 -- docker compose …` form).

---

## Dependencies & execution order

### Phase dependencies

| Phase | Depends on | Notes |
|---|---|---|
| Setup (Phase 1) | nothing | |
| Foundational (Phase 2) | Setup | Blocks every story |
| US1 (Phase 3) | Foundational | The MVP. It provides `compose.yaml` and the smoke workspace that later stories extend |
| US2 (Phase 4) | Foundational | Its code and tests are independent of US1. T048 edits `compose.yaml` and the smoke check, so it runs after T029 |
| US3 (Phase 5) | US2 for `TelemetrySetup` wiring in `TeamPulseDefaults.cs`, and US1 for the gateway, collector and Grafana files | |
| US4 (Phase 6) | Foundational | Independent. T064 needs the gateway from US1 |
| US5 (Phase 7) | Foundational | Independent. T070 needs the smoke workspace from US1 |
| Polish (Phase 8) | all stories | |

### Within each story

- Write the tests first and confirm they fail.
- Configuration and options come before setup code, which comes before the wiring in
  `TeamPulseDefaults.cs` and before the Compose and smoke integration.
- Validate against quickstart.md at each checkpoint.

### Parallel opportunities

- **Setup:** T002–T004.
- **Foundational:** T006–T013 and T016–T018.
- **US1:** tests T020–T023, then T025–T028, before T029.
- **US2:** tests T032–T039, then T040 and T042–T045, before T046.
- **US3:** T049, T050, T051 and T054.
- **US4:** tests T056–T058, then T061 and T062.
- **US5:** tests T065 and T066.
- **Across stories:** once Foundational is done, US2, US4 and US5 can be worked on alongside
  US1.

## Parallel example: User Story 2

```text
Task: "TestTokens.cs in backend/building-blocks/TeamPulse.BuildingBlocks.Testing/"
Task: "AuthorizationPolicyTests.cs in backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Authentication/"
Task: "ErrorHandlingTests.cs in backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Errors/"
Task: "CorrelationTests.cs in backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Correlation/"
Task: "JsonFormatterTests.cs in backend/building-blocks/TeamPulse.BuildingBlocks.Tests/Logging/"
# then, in parallel:
Task: "ProblemDetailsSetup.cs", "CorrelationMiddleware.cs", "TeamPulseJsonFormatter.cs", "OpenApiSetup.cs"
```

## Implementation strategy

### MVP first (User Story 1)

1. Phase 1 (Setup), then Phase 2 (Foundational).
2. Phase 3 (US1). **Stop and validate:** `docker compose up -d --wait` and the smoke `health`,
   `gateway` and `db-isolation` checks pass, and the app loads in a Windows browser.

### Incremental delivery

1. **US2:** the security and error baseline that slice 3 (Identity) builds on directly.
2. **US3:** observability.
3. **US4:** the UI foundation.
4. **US5:** the event bus skeleton.
5. **Polish:** CI, scans, the full quickstart run and CLAUDE.md commands.

Each story ends at a checkpoint that can be committed separately.

## Notes

- Never add a `Co-Authored-By` trailer when committing. Commit only when the user asks.
- Keep BuildingBlocks free of domain types (FR-023).
- Any deviation from research.md, such as a fallback image tag, is recorded there in the same
  task.
