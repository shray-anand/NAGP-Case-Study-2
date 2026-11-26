# Research: Platform Foundation

**Phase 0 output for [plan.md](plan.md).** The Technical Context left no `NEEDS CLARIFICATION`
items open. Each entry below records:
- **Decision:** what was chosen
- **Rationale:** why it was chosen
- **Alternatives considered:** what else was weighed

Versions were checked against official sources on 2026-11-24.

## R1. Pinned versions

- **Decision:** every pin below is a stable release at least two weeks old on 2026-11-24, with
  one exception: nginx is pinned to a one-day-old security release. Versions are pinned in:
  - `global.json` and `Directory.Packages.props` (.NET)
  - the root `package.json` and the lockfile (npm)
  - the Compose and Dockerfile image tags

**.NET**

| Component | Pin | Notes |
|---|---|---|
| .NET | SDK `10.0.404`, runtime `10.0.15` (LTS, supported to 2028-11-14) | `global.json` pins `10.0.400` with `rollForward: latestFeature`, so the locally installed 10.0.401 works. It also sets `test.runner = Microsoft.Testing.Platform` |
| Build and runtime images | `mcr.microsoft.com/dotnet/sdk:10.0.404-alpine3.24`, `mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24` | |
| `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.OpenApi`, `Microsoft.AspNetCore.Mvc.Testing` | `10.0.15` | Same patch as the runtime |
| `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Exporter.OpenTelemetryProtocol` | `1.20.1` | 1.21.0 is a day short of two weeks old; bump it in a later slice |
| `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http` | `1.20.2` | |
| `Microsoft.OpenApi`, `Microsoft.OpenApi.YamlReader` | `2.13.0` | Stays on 2.x because ASP.NET Core 10's OpenAPI package needs `[2.13.0, 3.0.0)`. YAML reading needs the separate reader package |
| `xunit.v3` | `4.0.3` | Runs on Microsoft.Testing.Platform v2. `xunit.runner.visualstudio` isn't needed |
| `xunit.v3.extensibility.core`, `xunit.v3.assert` | same release as `xunit.v3` | For the non-executable `BuildingBlocks.Testing` library. The release train is assumed to match; confirm on nuget.org at T006 |

**Node and front end**

| Component | Pin | Notes |
|---|---|---|
| Node.js | `26.13.1` (Active LTS, end of life 2029-04-30) | Set in `.nvmrc` and `engines`. Type stripping is stable and runs without a flag (R12) |
| Node image | `node:26.13.1-alpine` | Alpine builds can lag security releases. If the tag is missing at implementation, use the newest published `26.x` Alpine tag |
| Lambda runtime (slice 5 onward) | `nodejs26.x` | Generally available since 2026-11-20 and deprecated 2029-04-30. It matches the local Node major. `nodejs24.x` is the fallback, and the code runs on both unchanged |
| `typescript` | `6.0.3` | TypeScript 7 (the native compiler) has no programmatic API. SvelteKit and `svelte-check` require `^6` |
| `@sveltejs/kit` | `3.1.1` | Major 3. Configuration lives in `vite.config.ts` (R13) |
| `svelte` | `5.57.3` | Runes |
| `@sveltejs/adapter-static` | `4.0.1` | |
| `@sveltejs/vite-plugin-svelte`, `vite` | `7.3.1`, `8.3.7` | |
| `svelte-check` | `4.7.8` | |
| `@stencil/core` | `4.45.2` | Stencil 5 is still a release candidate |
| `@stencil/vitest` | `1.16.1` | Stencil's recommended test runner. The Jest runner is deprecated |
| `vitest` | `5.1.0` | Shared by the app, the library and the token tests |
| `@testing-library/svelte` | `5.4.2` | Used with the `jsdom` environment that the Svelte docs recommend. `jsdom` itself is pinned by the lockfile at implementation |
| `ajv` | `8.20.0` | |

**Container images**

| Image | Pin | Notes |
|---|---|---|
| nginx | `nginx:1.30.8-alpine-otel` | **Exception to the two-week rule:** 1.30.7 and 1.30.8 fix ten CVEs, and this is the public-facing gateway. The config must `load_module modules/ngx_otel_module.so` |
| postgres | `postgres:18.6-alpine3.24` | Matches RDS PostgreSQL 18.6, the newest major generally available on RDS. Whether `db.t4g.micro` supports 18 is unconfirmed, so slice 9 checks first with `aws rds describe-orderable-db-instance-options`. If it isn't supported, move both sides to 17 before any data exists |
| DynamoDB Local | `amazon/dynamodb-local:3.3.2` | |
| ElasticMQ | `softwaremill/elasticmq-native:1.7.1` | 2.0 is a release candidate and moves to distroless (R9) |
| OTel Collector | `otel/opentelemetry-collector-contrib:0.165.0` | Includes `syslogreceiver` and `otlphttpexporter`. There is no Loki exporter, so logs go to Loki over OTLP |
| Jaeger | `jaegertracing/jaeger:2.23.0` | OTLP on 4317 and 4318, UI on 16686 |
| Loki | `grafana/loki:3.7.9` | Native OTLP at `/otlp/v1/logs`. Structured metadata is on by default |
| Grafana | `grafana/grafana:13.3.1` | |
| Alpine (secrets-init) | `alpine:3.24.4` | |
| gitleaks (CI) | `ghcr.io/gitleaks/gitleaks:v8.30.1` | The latest release found, but not confirmed on the releases page. Confirm at implementation |

- **Rationale:**
  - **.NET 10 over .NET 11:** .NET 11 went GA on 2026-11-10 with the same support end date as
    10. It is two weeks old, isn't installed, and the OpenTelemetry packages only just added
    `net11.0`.
  - **Node 26 over 24:** Node 26 is the Active LTS line. It is already installed locally, and
    Lambda supports it.
- **Alternatives considered:**
  - **`nodejs24.x` for everything:** passes the two-week rule on the Lambda side, but Node 24 is
    in maintenance, and local development already uses 26.
  - **TypeScript 7:** not usable by the Svelte toolchain yet.

**Sources:**
- [Lambda runtimes](https://docs.aws.amazon.com/lambda/latest/dg/lambda-runtimes.html)
- [RDS PostgreSQL versions](https://docs.aws.amazon.com/AmazonRDS/latest/PostgreSQLReleaseNotes/postgresql-versions.html)
- [.NET release index](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json)
- [Node.js releases](https://github.com/nodejs/Release), [Node.js TypeScript](https://nodejs.org/api/typescript.html)
- [Stencil testing](https://stenciljs.com/docs/testing-overview), [Stencil custom elements](https://stenciljs.com/docs/custom-elements)
- [SvelteKit configuration](https://svelte.dev/docs/kit/configuration), [SvelteKit SPA](https://svelte.dev/docs/kit/single-page-apps)
- [TypeScript 7.0](https://devblogs.microsoft.com/typescript/announcing-typescript-7-0/)
- [xUnit v3 on MTP](https://xunit.net/docs/getting-started/v3/microsoft-testing-platform)
- [nginx changes](https://nginx.org/en/CHANGES-1.30)
- [Collector releases](https://github.com/open-telemetry/opentelemetry-collector-releases/releases)
- [Loki releases](https://github.com/grafana/loki/releases)
- [Grafana releases](https://github.com/grafana/grafana/releases)
- [gitleaks](https://github.com/gitleaks/gitleaks)
- Package registries: [npmjs.com](https://www.npmjs.com), [nuget.org](https://www.nuget.org)

## R2. Structured logging

- **Decision:** use the built-in `Microsoft.Extensions.Logging` stack with a small custom
  `ConsoleFormatter` in BuildingBlocks. It writes the flat JSON shape in data model section 4.
  The OpenTelemetry logging provider exports the same entries over OTLP when
  `OTEL_EXPORTER_OTLP_ENDPOINT` is set, with scopes included so `correlationId` becomes a log
  attribute.
- **Rationale:**
  - FR-017 requires `service`, `correlationId` and `traceId` on every line.
  - The built-in `JsonConsoleFormatter` can't add a constant `service` field, and it nests
    scopes in an array, which makes CloudWatch metric filters (`$.eventName`) awkward.
  - A formatter of about 80 lines avoids adding a logging framework.
- **Alternatives considered:**
  - **Serilog with enrichers:** familiar, but it replaces the MEL provider pipeline, so the
    OTel log export would need a second sink and more configuration.
  - **Built-in JSON formatter as-is:** fails FR-017.

## R3. Token validation

- **Decision:** `Microsoft.AspNetCore.Authentication.JwtBearer`, configured once in
  BuildingBlocks:
  - `MapInboundClaims = false`, so `sub` and `role` keep their names
  - `RoleClaimType = "role"`
  - `ValidAlgorithms = ["RS256"]`
  - issuer, audience, lifetime and signing-key validation turned on
  - `ClockSkew = 60 s`
  - `RequireSignedTokens` and `RequireExpirationTime` turned on

  Further behaviour:
  - **Required claims:** checked in `OnTokenValidated`, which fails with `missing_claim`.
  - **Authorization:** the fallback policy requires an authenticated user, so endpoints are
    protected by default. Named policies `employee`, `manager` and `admin` each require that
    role.
  - **Failure logging:** `auth_failed` is logged exactly once per rejection, in `OnChallenge`.
    The reason comes from `AuthenticateFailure`, or is `missing_token` when there is none.
  - **PII:** IdentityModel's PII logging stays off, so exception messages never contain token
    content.
- **Rationale:**
  - This meets FR-012 to FR-014 with framework code only.
  - Pinning the algorithm list blocks `alg: none` and HS256 key confusion.
  - Logging in `OnChallenge` rather than `OnAuthenticationFailed` gives exactly one event per
    rejection, including when the token is missing (SC-004).
- **Alternatives considered:**
  - **Custom middleware:** reimplements security-critical code.
  - **JWKS discovery:** rejected in D5.
- **Testing:** `BuildingBlocks.Testing` generates a fresh RSA key pair for each test run and
  builds tokens with each defect: expired, wrong issuer, wrong audience, tampered, `alg: none`,
  HS256 signed with the public key, missing `role` or `team_id`, and a manager without
  `managed_team_id`.

## R4. Standard errors

- **Decision:** built-in `AddProblemDetails`, `UseExceptionHandler` and `UseStatusCodePages`.
  A `CustomizeProblemDetails` callback adds `correlationId` and `traceId` and removes anything
  internal. Unhandled exceptions are logged once with `eventName = unhandled_exception`.
- **Rationale:** RFC 9457 is the framework default, and status-code pages turn the empty
  401, 403 and 404 bodies into problem details, so FR-015 holds everywhere.
- **Alternatives considered:** a custom error envelope, which is non-standard and adds more
  code.

## R5. Correlation

- **Decision:**
  - **Header:** `X-Correlation-ID`, format `^[A-Za-z0-9._-]{1,64}$`.
  - **Gateway:** an nginx `map` keeps a valid inbound value, or falls back to `$request_id`.
    The gateway hides the upstream copy of the header and adds its own, so the response
    carries exactly one.
  - **Services:** a BuildingBlocks middleware applies the same rule. This matters in AWS, where
    the ALB doesn't add the header. It opens a logging scope, tags the current `Activity`, and
    sets the response header.
  - **Outgoing calls:** a `DelegatingHandler`, registered through `ConfigureHttpClientDefaults`,
    copies the ID onto outgoing calls.
  - **Tracing:** W3C `traceparent` propagation comes from the OpenTelemetry ASP.NET Core and
    HttpClient instrumentation.
- **Rationale:** both environments follow one rule, and the code is in one place.
- **Alternatives considered:** `traceparent` alone. Trace IDs can't be set by the caller and
  are less readable, and the spec asks for a correlation ID.

## R6. API description and contract tests

- **Decision:** the built-in `Microsoft.AspNetCore.OpenApi` serves the document at
  `<prefix>/openapi/v1.json`, with anonymous access. A document transformer adds the bearer
  security scheme.
  - **Comparison:** contract tests read `contracts/openapi/<service>.yaml` with `Microsoft.OpenApi`
    and its YAML reader. They compare the path set, the operations per path, response status
    codes and security requirements.
  - **Sharing:** the comparison helper and a `ServiceConformanceTests<TProgram>` base class live
    in `TeamPulse.BuildingBlocks.Testing`. Each service's test project subclasses them in a few
    lines.
  - **Health check:** `/health` is left out of the contract, because it isn't under the prefix
    or routed through the gateway.
- **Rationale:** this uses the framework's own generator, makes the contract comparison
  semantic rather than textual, and keeps the per-service test code minimal (DRY).
- **Alternatives considered:**
  - **Swashbuckle:** an extra dependency now that ASP.NET Core has a built-in generator.
  - **Textual diff:** fragile against formatting and ordering.
  - **Copying the tests into each service:** five copies.

## R7. Local secrets

- **Decision:** a `secrets-init` container (Alpine with openssl).
  - **Generation:** it generates the secret set described in data model section 10 into a
    `secrets-master` volume.
  - **All-or-nothing:** it writes to a staging folder and then renames it.
  - **Copies:** on every start it copies each consumer's files into that consumer's own volume
    (`secrets-postgres`, `secrets-identity`, and so on). The copy is re-done each time, so an
    interrupted copy fixes itself on the next start.
  - **Staying alive:** it then writes a done-file and sleeps. Its healthcheck turns healthy only
    once the done-file exists, and consumers depend on it with `service_healthy`.
  - **Mounting:** each consumer mounts only its own volume, read-only, at
    `/run/secrets/teampulse`.
  - **Services:** read the files with the .NET key-per-file configuration provider. The
    provider is optional, so in ECS, where the directory doesn't exist, it does nothing.
  - **Postgres:** uses `POSTGRES_PASSWORD_FILE` and an init script that reads each service's
    password file.
- **Rationale:**
  - FR-004 asks for one start command with no secrets committed.
  - The secrets live only in a local, uncommitted volume (Principle VI) and never in an image.
  - Switching between local and AWS stays configuration-only (Principle V).
  - `down -v` resets everything.
- **Alternatives considered:**
  - **Copying `.env.example` with fixed development passwords:** commits secrets and adds a
    manual step.
  - **Compose `secrets:` from host files:** the files must exist before `up`, so this needs a
    host script with bash and PowerShell variants.
  - **Bind-mounting `./.local/secrets`:** UID and permission problems on Linux hosts, and reset
    needs a second, OS-specific command.
  - **One volume mounted with Compose `subpath` per consumer:** fewer volumes, but `subpath`
    needs Engine 26 or later and is reported to behave inconsistently with local named volumes
    ([moby#47687](https://github.com/moby/moby/issues/47687),
    [forum thread](https://forums.docker.com/t/volume-subpath-in-docker-compose/143463)).
  - **One shared volume mounted whole into every consumer:** simplest, but every container
    could read every secret, including Identity's signing key.
  - **A one-shot init container that exits:** `docker compose up --wait` is reported to fail
    when a one-shot init container exits, even with code 0
    ([compose#11774](https://www.github.com/docker/compose/issues/11774),
    [forum report](https://forums.docker.com/t/behavior-of-up-wait-changed/147699)). The
    healthy done-file pattern is the workaround suggested in that issue.

## R8. Gateway

- **Decision:** the official nginx image's OpenTelemetry variant, which bundles
  `ngx_otel_module`.
  - **Routing:** a `resolver 127.0.0.11` with variable `proxy_pass` targets, so upstream names
    resolve when a request arrives. The gateway therefore starts and serves even when a service
    is down (FR-011).
  - **Errors:** `error_page` maps 404, 502 and 504 to small problem+json responses. An
    unreachable upstream (502) becomes `503 Service Unavailable`.
  - **Access log:** written as JSON (`escape=json`) to stdout and to the collector over syslog.
  - **Static app:** `try_files $uri $uri/ /200.html` provides the SPA fallback (R13).
  - **Build:** the image is a multi-stage build that compiles the component library and the
    app, then copies the static output into nginx.
- **Rationale:**
  - It mirrors the ALB path rules (D1).
  - The OTel module adds the gateway span that US3 asks for.
  - Syslog gets gateway logs into Loki without host-specific Docker log scraping.
- **Alternatives considered:**
  - **Traefik or Caddy:** routing by labels hides the rules that the ALB mirrors, and gateway
    access logs would still need an extra path into Loki.
  - **Scraping Docker logs from the collector:** needs host daemon paths that differ on Docker
    Desktop.

## R9. Healthchecks

- **Decision:** a Compose healthcheck wherever the image has a client to run it. The smoke check
  probes the rest over the network. A container's dependents wait for `service_healthy` only
  when they really need it at startup. In this slice that's only `secrets-init` (FR-005).

  | Component | Healthcheck | Basis |
  |---|---|---|
  | Six services | `wget -qO- http://localhost:8080/health` | busybox in the .NET Alpine image |
  | gateway | `wget -qO- http://localhost/healthz` | busybox in the nginx Alpine image |
  | event-dispatcher | `wget -qO- http://localhost:8080/health` | busybox in the Node Alpine image |
  | postgres | `pg_isready -U postgres` | bundled |
  | secrets-init | `test -f /run/teampulse/done` | the done-file pattern (R7) |
  | grafana | `wget -qO- http://localhost:3000/api/health` | client available in the image |
  | elasticmq | `wget -qO- "http://localhost:9324/?Action=ListQueues"` | The 1.7.x native image is Alpine with busybox. `ListQueues` is a documented SQS call, which avoids relying on the `/health` port. The 2.x images are distroless, so revisit before upgrading |
  | dynamodb-local | `curl -s -o /dev/null http://localhost:8000` (any HTTP response passes) | The image is built on Amazon Linux 2023, whose container images include `curl-minimal`. This is unconfirmed until it's run, so the fallback is a `bash` `/dev/tcp` probe |
  | otel-collector | none: the image is `scratch` | Smoke check: `http://otel-collector:13133/` (the `health_check` extension) |
  | jaeger | none | Smoke check: `http://jaeger:16686/` |
  | loki | none | Smoke check: `http://loki:3100/ready` |

- **Rationale:** `docker compose up --wait` waits until containers are healthy, or merely
  running when they have no healthcheck. Each probe runs inside its own image, with no extra
  layers.
- **Alternatives considered:**
  - **A sidecar that probes everything:** one more container, and Compose state would still
    show the probed containers without health.
  - **Adding curl to third-party images:** custom image builds for stand-ins.

## R10. Docker requirements

- **Decision:**
  - **Required:** Docker Desktop, or Docker Engine with the Compose plugin (`docker
    compose`, not the old `docker-compose`). The stack uses only long-standing Compose
    features: `--wait`,
    `depends_on.condition`, healthchecks, named volumes and `deploy.resources.limits`.
  - **Avoided:** volume `subpath` (R7) and one-shot init containers (R7). Both have known
    problems.
  - **Ports:** published ports use the `127.0.0.1:` host IP (FR-006).
  - **Images:** every base image is multi-architecture (`amd64` and `arm64`), so Apple silicon
    works.
- **Rationale:** the stack runs on any reasonably current Docker install, with no version
  hunting for evaluators.
- **Alternatives considered:** requiring a minimum Engine version for `subpath`, which was
  rejected along with `subpath` itself (R7).

## R11. Telemetry pipeline

- **Decision:**
  - **Collector:** OpenTelemetry Collector (contrib) with these receivers, processors and
    exporters:
    - receivers: `otlp` (gRPC 4317, HTTP 4318), and `syslog` (UDP 54526) for the gateway access
      log
    - the syslog pipeline parses the JSON body, uses a `trace_parser` to set the record's trace
      ID, and has a `resource` processor that sets `service.name=gateway`
    - processors: `memory_limiter` and `batch`
    - exporters: traces go to Jaeger over OTLP, logs go to Loki's native OTLP endpoint through
      `otlphttp`
  - **Jaeger v2:** all-in-one, with in-memory storage.
  - **Loki 3:** single-binary, with filesystem storage in a volume.
  - **Grafana:** anonymous access as `Editor`, because Explore needs Editor rights. It is safe
    only because Grafana is bound to loopback (FR-006). Loki and Jaeger data sources are
    provisioned. Loki's derived field turns the `trace_id` structured metadata into a Jaeger link, and Jaeger's
    trace-to-logs links back to Loki.
- **Rationale:** a single viewer (Grafana) for logs and traces (SC-003), matching D8. OTLP
  everywhere means the services need no exporter specific to a backend.
- **Alternatives considered:**
  - **Jaeger UI alone:** no logs.
  - **Grafana Tempo instead of Jaeger:** D8 already chose Jaeger.
  - **Promtail or Alloy:** an extra agent, now that Loki accepts OTLP.

## R12. Event dispatcher

- **Decision:**
  - **Runtime:** Node.js on the same major as the Lambda runtime, TypeScript run through Node's
    built-in type stripping, so there's no build step.
  - **Server and validation:** `node:http` with no web framework, plus `ajv` (draft 2020-12)
    to validate `routing.json` at startup.
  - **Tests:** with the built-in `node:test` runner.
  - **Routing file:** baked into the image at build time from `contracts/events/`.
- **Rationale:** two endpoints don't justify a framework. Matching Node majors with Lambda lets
  slice 5 import the Lambda handlers in-process unchanged.
- **Alternatives considered:**
  - **Express or Fastify:** unnecessary for two endpoints.
  - **A compile step with tsc:** an extra build for an infrastructure container.

## R13. Frontend

- **Decision:**
  - **App (SvelteKit 3):** configuration lives in `vite.config.ts` as
    `sveltekit({ adapter: adapter({ fallback: '200.html' }) })`. SvelteKit 3 no longer supports
    `svelte.config.js`.
    - The root `+layout.ts` sets `export const ssr = false`, which makes it a pure single-page
      app.
    - nginx serves unknown paths from `/200.html`, and in AWS the CloudFront Function rewrites
      to `/200.html`. The SvelteKit docs advise against `index.html` as the fallback because it
      can clash with prerendering.
  - **Registering components:** `hooks.client.ts` exports an `init` hook that calls the
    library's `defineCustomElements()` once.
  - **Library output:** Stencil 4 with the `dist-custom-elements` output target and
    `customElementsExportBehavior: 'bundle'`. This gives one `defineCustomElements()` plus
    per-component modules, the target Stencil recommends for apps with a bundler. A `www`
    target serves the preview page on port 3333.
  - **Svelte typings:** the library ships a small Svelte typings file (`svelteHTML`
    IntrinsicElements) next to Stencil's generated `components.d.ts`.
  - **Tokens:** `frontend/ui-components/src/tokens/tokens.css` is the single source. It is exported
    as `@teampulse/ui-components/tokens.css` and imported once in the app's root layout.
    Components read the tokens through CSS custom properties, which inherit through the
    shadow DOM.
  - **Tests:**
    - The library uses `@stencil/vitest`.
    - The app uses Vitest with `jsdom` and `@testing-library/svelte`.
    - A plain Vitest contrast test parses `tokens.css` and checks the pairs in data model
      section 8 against WCAG's 4.5:1.
    - A token-usage test scans the app's `.svelte` and `.css` style blocks for colour
      literals (hex, `rgb()`, `hsl()`, named colours) and for length literals in the spacing,
      font size, radius and shadow properties (FR-031).
  - **Type checking:** `svelte-check` and `tsc --noEmit` run as the `lint` scripts.
- **Rationale:**
  - It follows each framework's current recommendation (sources in R1).
  - One token file feeds both UI parts (SC-005).
  - The token-usage test enforces FR-031 with no linter plugins whose versions couldn't be
    confirmed.
- **Alternatives considered:**
  - **Stencil's `dist` lazy loader:** an extra runtime loader that's useful only without a
    bundler.
  - **Stencil's Jest runner:** deprecated in Stencil 4.43 and removed in 5.
  - **stylelint with `stylelint-declaration-strict-value` and `postcss-html`:** three
    dependencies to check `.svelte` style blocks, and their current versions couldn't be
    confirmed.
  - **Style Dictionary:** a token build step that one CSS file doesn't need.

## R14. Repository tooling

- **Decision:** the toolchain files sit at the top of the part they configure (system design
  section 10, D12):
  - **.NET, in `backend/`:** `TeamPulse.slnx`, `Directory.Build.props` (`net10.0`, nullable,
    implicit usings, warnings as errors, analyzers), `Directory.Packages.props` (central package
    management), and `global.json` (SDK pin with `rollForward: latestFeature`). `dotnet`
    commands run from `backend/`, because `global.json` is found from the working directory.
  - **Node, at the repository root:** `package.json` (npm workspaces: `frontend/web`, `frontend/ui-components`,
    `infra/local/event-dispatcher`, `infra/local/smoke`, plus `engines`), `.nvmrc`, and
    `tsconfig.base.json`, which each workspace extends.
  - **Shared, at the repository root:** `.editorconfig`, `.dockerignore` and `.env.example`.
  - **CI:** `.github/workflows/ci.yml` runs four jobs:
    - `dotnet build` and `dotnet test`
    - `npm ci`, lint, type-check, test and build
    - `docker compose up -d --wait`, then `docker compose run --rm smoke`
    - a gitleaks scan of the full history
- **Rationale:** FR-038 asks for each version to be defined once. The CI jobs automate SC-002,
  SC-004 and SC-006.
- **Alternatives considered:** per-project versions, which drift. Nx or Turborepo add a task
  runner that two npm packages don't need.

## R15. Service images

- **Decision:**
  - **Dockerfile:** one per service folder, using `backend/` as the build context because it
    needs the props files in `backend/` and BuildingBlocks. It is a multi-stage build: an SDK
    Alpine image builds, an ASP.NET Alpine image runs.
  - **Runtime:** a non-root user (`$APP_UID`) on port 8080, the image default.
  - **Healthcheck:** `wget -qO- http://localhost:8080/health`, using busybox.
  - **Build cache:** `backend/.dockerignore` excludes `bin/`, `obj/` and the test projects.
- **Rationale:**
  - Alpine includes a healthcheck client.
  - The same image runs in ECS (FR-025).
  - Each service stays independently buildable (D12).
- **Alternatives considered:**
  - **Chiseled images:** have no shell or client for a healthcheck, so they'd need a
    self-probe mode in every service.
  - **One shared parameterized Dockerfile:** less duplication, but it breaks the
    self-contained service folder from D12.

## R16. Memory budget

- **Decision:** Compose sets `deploy.resources.limits.memory` on each container. The total
  stays at or below about 3.3 GB:

  | Containers | Limit each |
  |---|---|
  | Six services | 192 MB |
  | postgres | 256 MB |
  | dynamodb-local | 512 MB |
  | elasticmq | 128 MB |
  | otel-collector | 256 MB |
  | jaeger | 256 MB |
  | loki | 256 MB |
  | grafana | 256 MB |
  | gateway | 64 MB |
  | event-dispatcher | 128 MB |
- **Rationale:** the 4 GB assumption in the spec. .NET honours container memory limits.
- **Alternatives considered:** no limits, which risks the Docker VM running out of memory on
  8 GB laptops.

## R17. Notification skeleton

- **Decision:** `TeamPulse.Notification.Worker`, an ASP.NET Core host that calls
  `AddTeamPulseDefaults` with no public API.
  - It gets logging, tracing, correlation and `/health`.
  - It has no OpenAPI document, no path prefix and no token settings.
  - Its SQS consumer arrives in slice 8.
- **Rationale:** ECS and Compose need `/health`, and the constitution requires ASP.NET Core
  hosting for services. The `.Worker` suffix says it has no API. System design section 10 notes
  the exception.
- **Alternatives considered:**
  - **Generic Host with no HTTP:** would need a separate health mechanism.
  - **Naming it `.Api`:** misleading.

## R18. Implementation findings (T030, T075)

Recorded during implementation on 2026-11-25. Each entry is either a fact the plan left
unconfirmed, or a deviation from the decisions above with its reason.

**Confirmed (research R1 and R9):**
- Every pinned image exists, including `node:26.13.1-alpine` and `ghcr.io/gitleaks/gitleaks:v8.30.1`.
  No fallback tag was needed.
- DynamoDB Local 3.3.2 ships `curl` (`/usr/bin/curl`), so its healthcheck and the quickstart
  step 8 commands work as written.
- The ElasticMQ `ListQueues` probe works with the image's busybox `wget`.
- Alpine 3.24 has `postgresql18-client`, which the smoke image installs.

**Deviations, each with its reason:**

| Area | What changed | Why |
|---|---|---|
| Repository layout | `backend/`, `frontend/` and `infra/local/` replace `src/` and `local/`. The .NET solution, props files and `global.json` live in `backend/` | The owner asked for a clear separation of backend, frontend, docs and the rest. System design D12 and section 10 were revised first |
| Service image build context | `backend/` instead of the repository root, with its own `backend/.dockerignore` | Follows from the layout: everything a service image needs is under `backend/` |
| DynamoDB Local | Runs as `user: "0:0"` | The image has no `/home/dynamodblocal/data` folder, so Docker creates the named volume owned by root and the image's user (uid 1000) can't write to it. A custom image was rejected in R9 |
| Container healthchecks | `127.0.0.1` instead of `localhost` for the gateway and Grafana | busybox `wget` tries `::1` first and nginx listens on IPv4 only |
| Grafana | Adds a `grafana-data` volume, `GF_DATABASE_WAL`, `GF_PLUGINS_PREINSTALL_DISABLED` and a list of disabled plugins, and raises `start_period` to 300 s | Grafana 13 runs about two minutes of database and unified-storage migrations on a fresh volume, and loaded 54 plugins in about 50 s, some of them downloaded from grafana.com. With these settings a restart with the volume takes 15–20 s and needs no network. The anonymous `Editor` role still works but is logged as deprecated in Grafana 13; recheck Explore access when upgrading |
| Collector exporters | `otlp_grpc` and `otlp_http` instead of `otlp` and `otlphttp` | Collector 0.165 logs the old names as deprecated aliases |
| Gateway errors | The problem locations use an empty `types {}` block | nginx otherwise derives the content type from the URI's extension, so `/api/habits/openapi/v1.json` got `application/json` on a 503 |
| Unmatched routes | BuildingBlocks maps an anonymous catch-all endpoint that returns 404 | ASP.NET Core applies the fallback authorization policy even when no endpoint matches, so an unknown path would be a 401 |
| Request logging | `Microsoft.AspNetCore` logs at `Warning`; CorrelationMiddleware writes one request line (method, path, status, duration) | The framework's request logs include the query string, which is never logged |
| `eventName` | Written only for snake_case catalog names such as `auth_failed` | Framework logs carry PascalCase event names, which would otherwise pollute the field CloudWatch metric filters count |
| Signing key | Each `RsaSecurityKey` gets its own `CryptoProviderFactory` | The default factory caches signature providers process-wide by key thumbprint. Two hosts with the same public key (as in tests) could get a provider whose RSA instance was already disposed |
| Startup failure | Services end with `return app.RunTeamPulse();`, which exits with code 1 on invalid configuration | An unhandled `OptionsValidationException` crashed the runtime with exit code 139 |
| Data protection log | `Microsoft.AspNetCore.DataProtection` logs at `Error` | Services are stateless, so the "keys not persisted" warning doesn't apply |
| xUnit v3 4.x | `Directory.Build.props` adds `using Xunit` to test projects | xUnit 4 no longer adds the global using |
| Test-only package | `OpenTelemetry.Exporter.InMemory` 1.20.1 | The telemetry tests assert on exported spans and log records |
| npm pins | `jsdom` 31.0.0, `@types/node` 26.6.6, `ajv-formats` 3.0.1 (for the envelope's `uuid` and `date-time` formats), and a root `overrides` entry pinning `vite` to 8.3.7 | The newest `jsdom` and `@types/node` were under two weeks old. Vitest pulled Vite 8.3.8, and two Vite copies break SvelteKit's plugin |
| SvelteKit 3 | `tsconfig.json` extends `$app/tsconfig`; `ClientInit` comes from `@sveltejs/kit/hooks` | SvelteKit 3 API changes |
| App tests on Windows | The `test` script runs Vitest through `frontend/web/scripts/vitest.mjs`, and Vitest uses `pool: 'threads'` | A lower-case drive letter in the working directory makes Node load Vite twice, because ES module URLs are case-sensitive. Forked workers also timed out on startup while the Compose stack was running |
| Stencil | The library tsconfig has no `noEmit` and excludes tests; `lint` uses `tsconfig.lint.json`; the `dist-custom-elements` copy destination is relative to the package root; specs run with `stencil-test --prod` | Stencil compiles through the TypeScript emit, so `noEmit` produced no components |
| secrets-init | A 32 MB memory limit | It isn't in the R16 table; it only runs a shell script and sleeps |

**Measurements (T075).** The work wasn't committed yet, so a clean clone was simulated:
- **Setup:** exactly the files git would include (233 files: no `node_modules`, `bin`, `obj` or
  build outputs) were copied to the WSL filesystem.
- **Machine:** Docker Engine in WSL 2 on Windows 11. The base images were already pulled, so the
  figures exclude downloads.

| Measurement | Result | Target |
|---|---|---|
| `docker compose build --no-cache` (every image from source) | 518 s | – |
| First `up -d --wait` on fresh volumes | 234 s, of which about 2 minutes is Grafana's one-time migrations | First start under 15 minutes including downloads (SC-001): 12.5 minutes plus image pulls |
| Later start (`down`, then `up -d --wait`) | 51 s | Under 3 minutes (SC-001) |
| Smoke checks on the clean copy | 32 of 32 `PASS` | All pass (SC-002) |
| Memory in use after first start (`docker stats`) | 725 MiB in total. Grafana used 204 of 256 MiB after its migrations, so its limit was raised to 384 MiB. Every other container stayed under 55% of its limit | Fits in 4 GB (R16); the limits now total about 3.4 GB |

Every other quickstart step was also run on the working stack:
- **Steps 4–7:** gateway routing, the 503 for a stopped service, the `demo-123` search in Loki
  linked to its Jaeger trace, and a telemetry outage with no failed requests.
- **Step 8:** restart, secret reuse, loopback-only ports, Postgres and DynamoDB persistence, and
  reset.
- **Step 9:** fail-fast exits with code 1 and names `Auth__Issuer`.
- **Step 10:** the dispatcher batch and its logs.
- **Step 11:** every test suite.
- **Step 12:** one token edit changes both the app and the preview.
- **Step 13:** gitleaks finds nothing in the history or the working tree.

CI (`.github/workflows/ci.yml`) has not run on GitHub yet. Each of its steps was run locally:
- the image check found no `appsettings*.json` and no gitleaks findings in any service image
- the 503 check gave the expected result
