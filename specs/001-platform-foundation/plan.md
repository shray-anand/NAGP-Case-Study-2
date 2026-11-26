# Implementation Plan: Platform Foundation

**Branch**: `001-platform-foundation` | **Date**: 2026-11-24 | **Spec**: [spec.md](spec.md)

**Input**: Feature specification from `specs/001-platform-foundation/spec.md`

## Summary

This slice builds the platform that every later slice runs on.

| Part | What it delivers |
|---|---|
| **Shared library** | `TeamPulse.BuildingBlocks`, the .NET library that gives each service, through one call pair (`AddTeamPulseDefaults` / `UseTeamPulseDefaults`): RS256 token validation with secure-by-default role policies, RFC 9457 errors, correlation IDs, flat JSON logs with a countable `auth_failed` event, OpenTelemetry, `/health` and the built-in OpenAPI document |
| **Service skeletons** | All six services wired to the library, with no domain endpoints yet |
| **Local stack** | One `docker compose up -d --wait` starts everything, with no AWS account. It consists of: an nginx gateway mirroring the ALB rules, PostgreSQL with one database and user per service, DynamoDB Local, ElasticMQ, a Node `event-dispatcher` skeleton that speaks EventBridge `PutEvents`, and an OTel Collector feeding Jaeger and Loki, viewed in Grafana |
| **Secrets** | Generated on the machine on first start and never committed |
| **UI** | A static SvelteKit shell that consumes a Stencil library. The library holds the design tokens and the first component, `tp-progress-ring` |
| **Verification** | Contracts, tests, a smoke-check container and CI prove each requirement |

## Technical Context

**Language/Version**:
- **C# 14 on .NET 10 LTS:** services and BuildingBlocks.
- **TypeScript 6 on Node.js 26 LTS:** event-dispatcher and smoke check, run through Node's
  built-in type stripping. Node 26 matches the `nodejs26.x` Lambda runtime used from slice 5.
- **Svelte 5 (runes) with SvelteKit 3:** the app.
- **Stencil:** the component library.

Exact pins are in [research.md](research.md), R1.

**Primary Dependencies**:
- **ASP.NET Core 10**, built-in features only: minimal APIs, JwtBearer, ProblemDetails,
  HealthChecks, `Microsoft.AspNetCore.OpenApi`, and key-per-file configuration.
- **OpenTelemetry .NET:** hosting, ASP.NET Core and HttpClient instrumentation, and the OTLP
  exporter.
- **Node:** `ajv` in the dispatcher.
- **Frontend:**
  - SvelteKit 3 with `@sveltejs/adapter-static`
  - Stencil with the `dist-custom-elements` output
  - Vitest, with `@testing-library/svelte` for the app and `@stencil/vitest` for the library
- **Infrastructure images:**
  - `nginx` (`-otel` variant)
  - `postgres`
  - `amazon/dynamodb-local`
  - `softwaremill/elasticmq-native`
  - `otel/opentelemetry-collector-contrib`
  - `jaegertracing/jaeger`
  - `grafana/loki`
  - `grafana/grafana`

**Storage**: this slice's code writes no business data. It provisions:
- PostgreSQL, matching the RDS major version (R1), with the `identity`, `habit`, `tracking`
  and `challenge` databases, a user each, and `CONNECT` revoked from `PUBLIC`.
- DynamoDB Local and ElasticMQ, which are empty until the slices that own their tables and
  queues.

**Testing**:
- **.NET:** xUnit v3 with `Microsoft.AspNetCore.Mvc.Testing`. Shared conformance and contract
  tests live in `TeamPulse.BuildingBlocks.Testing`.
- **Dispatcher:** `node:test`.
- **App:** Vitest.
- **Library:** `@stencil/vitest` (R13), plus a plain Vitest contrast test on the tokens.
- **Stack:** a smoke-check container (`docker compose run --rm smoke`).
- **CI:** GitHub Actions, including a gitleaks history scan.

**Target Platform**:
- Linux containers (`amd64` and `arm64`) under Docker Desktop or Engine with the Compose plugin, on
  Windows 11, macOS and Linux hosts.
- The same images later run on ECS Fargate.
- The app builds to static files for nginx locally and for S3 and CloudFront in AWS.

**Project Type**: a polyglot monorepo containing:
- six ASP.NET Core services and a shared library
- local infrastructure containers
- a static single-page app
- a web component library

**Performance Goals**:
- **First start:** under 15 minutes, including image downloads (SC-001).
- **Later starts:** healthy in under 3 minutes (SC-001).
- **Health checks:** `/health` answers in under 100 ms.

**Constraints**:
- **Memory:** the whole stack fits in 4 GB of memory available to Docker (R16).
- **Ports:** only the gateway and Grafana are published, bound to `127.0.0.1`.
- **Secrets:** zero secrets in the repository or in images.
- **Images:** the same service images run locally and in AWS.
- **Evaluators:** need only Docker.
- **Configuration:** environment variables only. Services have no `appsettings.json`.

**Scale/Scope**:
- 6 service skeletons.
- 17 Compose entries:
  - the 6 services
  - gateway, secrets-init, postgres, dynamodb-local, elasticmq, event-dispatcher
  - otel-collector, jaeger, loki, grafana
  - `smoke`, in a `tools` profile that `up` doesn't start
- 5 OpenAPI skeletons and 3 event contract files.
- 1 UI component and 1 app shell.

## Constitution Check

*GATE: must pass before Phase 0 research, and again after Phase 1 design.* The check is against
constitution v1.3.0.

| Principle / gate | Status | Evidence in this plan |
|---|---|---|
| **I. Privacy by Aggregation** | PASS | No wellness data exists yet. The log rules forbid tokens, bodies, query strings, event `data` and wellness details (data model section 4). The dispatcher logs envelope metadata only. IdentityModel PII logging stays off (R3) |
| **II. Service Autonomy** | PASS | Exactly six services, each in its own folder with its own image (D12). Gateway, dispatcher, collector, secrets-init and smoke are infrastructure, not services. Each service has its own database and user, with `CONNECT` revoked from `PUBLIC`, and the smoke check verifies the isolation. BuildingBlocks holds no domain types (FR-023) |
| **III. Contract-First** | PASS | The OpenAPI skeletons and the event envelope and routing schemas were committed in Phase 1, before any code. Every public service has a contract test (R6) |
| **IV. Event-Driven Processing** | PASS (not exercised) | No service publishes yet. The dispatcher accepts and routes but doesn't deliver (FR-029). The outbox arrives in slice 4, following the library rule in system design section 7 |
| **V. Local–Cloud Parity** | PASS | A single `docker compose up` with no AWS account. Stand-ins exist for RDS, DynamoDB, EventBridge, SQS and Secrets Manager. The same images run on ECS. Local and cloud differ only in configuration: the key-per-file directory is optional and absent on ECS, and endpoints come from environment variables |
| **VI. Secure by Default** | PASS | Secrets are generated locally into uncommitted Docker volumes, never into images or the repo (R7). Principle VI's wording allows generated secret files, and the design records the choice as D15. Non-secret configuration comes from environment variables. Every non-public endpoint requires a token through the fallback policy, and roles are enforced with policies (R3). Published ports are loopback-only. The IAM and subnet rules apply from slice 9 |
| **VII. Observable Services** | PASS | Logs are JSON on stdout (R2). Correlation IDs travel through gateway, service, outgoing HTTP and the envelope (R5). Every service exposes `/health`. `auth_failed` is a countable event for the alarm |
| **Platform constraints** | PASS | SvelteKit uses runes only and builds with `adapter-static`. The Stencil library holds the components and the tokens. Services use .NET and ASP.NET Core. Node is used only for infrastructure containers, the same language as the Lambdas, so no new backend language is introduced. Versions are recorded in CLAUDE.md |
| **Quality gates** | PASS (planned) | Unit tests: BuildingBlocks, dispatcher, the contrast test. Contract tests: five services. Authorization tests: every token rejection reason and every role policy. Compose end-to-end: the smoke check. Docs: the README setup section and the contract files |

Nothing needs a justified violation. The items that go beyond the simplest possible design are
listed under Complexity Tracking.

**Re-check after Phase 1:** PASS. The data model, the contracts and the quickstart add no
service, store or language. The secrets design changed during research (R7) to avoid two Docker
pitfalls, and it still meets Principles V and VI.

## Project Structure

### Documentation (this feature)

```text
specs/001-platform-foundation/
├── spec.md
├── plan.md                 # this file
├── research.md             # Phase 0
├── data-model.md           # Phase 1
├── quickstart.md           # Phase 1
├── contracts/              # Phase 1: index + slice-specific interfaces
│   ├── README.md
│   ├── gateway-routing.md
│   ├── event-dispatcher-putevents.md
│   └── ui-components.md
├── checklists/requirements.md
└── tasks.md                # Phase 2 (/speckit-tasks)
```

### Source Code (repository root)

The top level separates backend, frontend, infrastructure and docs (system design section 10,
D12).

```text
package.json / package-lock.json  # npm workspaces (frontend + infra/local tools) + engines
.nvmrc  tsconfig.base.json  .editorconfig  .dockerignore  .env.example
.github/workflows/ci.yml
compose.yaml
README.md                      # setup section added (FR-008)

contracts/                     # canonical, created in Phase 1; shared by backend and frontend
├── openapi/{identity,habit,tracking,challenge,insight}.yaml
└── events/{envelope.schema.json,routing.schema.json,routing.json}

backend/                       # all .NET; run dotnet commands from here
├── TeamPulse.slnx
├── Directory.Build.props      # net10.0, nullable, analyzers, warnings as errors
├── Directory.Packages.props   # central NuGet versions
├── global.json                # .NET SDK pin + Microsoft.Testing.Platform runner
├── .dockerignore              # service images build with backend/ as the context
├── building-blocks/
│   ├── TeamPulse.BuildingBlocks/
│   │   ├── TeamPulseDefaults.cs        # AddTeamPulseDefaults / UseTeamPulseDefaults
│   │   ├── Authentication/             # JwtBearer setup, policies, CallerContext, auth_failed
│   │   ├── Correlation/                # middleware + outgoing DelegatingHandler
│   │   ├── Errors/                     # ProblemDetails customisation
│   │   ├── Logging/                    # TeamPulse JSON console formatter
│   │   ├── Telemetry/                  # OpenTelemetry wiring
│   │   ├── OpenApi/                    # document + bearer scheme transformer
│   │   └── Configuration/              # options validation, key-per-file
│   ├── TeamPulse.BuildingBlocks.Testing/   # test tokens, contract comparer, conformance base
│   └── TeamPulse.BuildingBlocks.Tests/
└── services/
    ├── identity/   {TeamPulse.Identity.Api/,  TeamPulse.Identity.Tests/,  Dockerfile}
    ├── habit/      {TeamPulse.Habit.Api/,     TeamPulse.Habit.Tests/,     Dockerfile}
    ├── tracking/   {TeamPulse.Tracking.Api/,  TeamPulse.Tracking.Tests/,  Dockerfile}
    ├── challenge/  {TeamPulse.Challenge.Api/, TeamPulse.Challenge.Tests/, Dockerfile}
    ├── insight/    {TeamPulse.Insight.Api/,   TeamPulse.Insight.Tests/,   Dockerfile}
    └── notification/ {TeamPulse.Notification.Worker/, TeamPulse.Notification.Tests/, Dockerfile}

frontend/
├── web/                                # SvelteKit app (@teampulse/web)
│   ├── src/routes/{+layout.svelte,+layout.ts,+page.svelte,+error.svelte}
│   ├── src/hooks.client.ts             # registers the component library
│   ├── src/tests/                      # layout, not-found and token-usage tests
│   └── vite.config.ts                  # sveltekit({ adapter-static, fallback 200.html })
└── ui-components/                      # Stencil library (@teampulse/ui-components)
    ├── src/tokens/tokens.css           # the only token definitions
    ├── src/components/tp-progress-ring/
    ├── src/index.html                  # preview page
    └── stencil.config.ts

infra/
└── local/
    ├── gateway/{Dockerfile,nginx.conf,errors/}      # builds web + library, serves via nginx-otel
    ├── secrets-init/{Dockerfile,secrets-init.sh}
    ├── postgres/init/01-service-databases.sh
    ├── event-dispatcher/{Dockerfile,package.json,src/,test/}
    ├── otel-collector/config.yaml
    ├── loki/config.yaml
    ├── grafana/provisioning/datasources/datasources.yaml
    └── smoke/{Dockerfile,package.json,src/}
```

**Structure Decision**: this follows the layout in system design section 10 (D12, revised
2026-11-25 to separate backend, frontend, infrastructure and docs at the top level). Notes:
- **Notification:** its project is `TeamPulse.Notification.Worker` because it has no public API
  (R17). Section 10 is updated to say so.
- **Not created yet:** `backend/lambdas/` and `infra/aws/` belong to slices 5 and 9.

## Complexity Tracking

Each item below goes beyond the simplest possible design, so each is justified, as the
constitution's quality gates require.

| Addition | Why needed | Simpler alternative rejected because |
|---|---|---|
| `secrets-init` container with a volume per consumer (R7) | FR-004: one start command, nothing committed, all-or-nothing generation, and each container sees only its own secrets | Copying `.env.example` with development passwords commits secrets. A single shared volume exposes Identity's signing key to every container. `subpath` mounts and one-shot init containers both have known Docker problems |
| Custom JSON console formatter (R2) | FR-017 needs `service` and `correlationId` as flat fields on every line, for CloudWatch metric filters | The built-in JSON formatter can't add a constant field and nests scopes in an array |
| Gateway access log over syslog to the collector (R8, R11) | US3 needs gateway entries in the same viewer as service logs | Scraping Docker logs needs host paths that differ on Docker Desktop. The Loki Docker driver needs a host plugin |
| `TeamPulse.BuildingBlocks.Testing` project (R6) | Five services run the same conformance and contract tests | Copying the tests into every service breaks DRY |
| Smoke-check container (FR-037) | Evaluators have only Docker. Host scripts would need bash and PowerShell versions | A manual checklist alone can't be automated in CI |
