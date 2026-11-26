# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Repository status

Slice 2 (platform foundation, `specs/001-platform-foundation/`) is built:
- BuildingBlocks
- six service skeletons with no domain endpoints
- the Compose stack with its smoke checks
- the SvelteKit shell and the Stencil library
- the event-dispatcher skeleton

Keep the commands below accurate when they change.

## Commands

**.NET** (run from `backend/`, because `global.json` is found from the working directory):
- `dotnet build`. Warnings are errors.
- `dotnet test`: every test project, on Microsoft.Testing.Platform.
- One project: `dotnet test --project building-blocks/TeamPulse.BuildingBlocks.Tests`.
- One test or class (xUnit v3 filter): `dotnet test --project building-blocks/TeamPulse.BuildingBlocks.Tests --filter-class "*TokenValidationTests"` or `--filter-method "*missing_token*"`.

**Node workspaces** (run from the repository root):
- `npm ci`.
- `npm run build`: the library first, then the app. Run it before `lint` and `test`, because the app uses the library's build output.
- `npm run lint`: `svelte-check` for the app, `tsc` for the rest.
- `npm test`.
- One workspace: `npm test -w @teampulse/web`. The other workspaces are `@teampulse/ui-components`, `@teampulse/event-dispatcher` and `@teampulse/smoke`.
- One test file: `npx vitest run src/tests/layout.test.ts` in `frontend/web/`, or `node --test test/routing.test.ts` in `infra/local/event-dispatcher/`.
- Library preview: `npm run start -w @teampulse/ui-components`, at http://localhost:3333.
- The app's `test` script goes through `frontend/web/scripts/vitest.mjs`. It fixes a lower-case drive letter in the working directory on Windows, which otherwise makes Node load Vite twice.

**Local stack.** Docker on this machine runs inside WSL (Ubuntu-24.04). Run compose from a WSL shell in `/mnt/c/Playground/NAGP/case-study-1`, or as `wsl -d Ubuntu-24.04 --cd /mnt/c/Playground/NAGP/case-study-1 -- docker compose …`:
- `docker compose up -d --wait`. Add `--build` after code changes.
- `docker compose run --rm smoke [all|health|gateway|db-isolation|api|correlation|dispatcher]`.
- `docker compose down`: keeps data and secrets. `docker compose down -v`: full reset.
- App: http://localhost:8080. Grafana: http://localhost:3000.
- Use `127.0.0.1`, not `localhost`, in container healthchecks: busybox `wget` tries `::1` first.

**Repository layout** (system design section 10, D12). Keep backend, frontend, infrastructure and docs separate at the top level:
- `backend/`: all .NET, including `TeamPulse.slnx`, the props files and `global.json`, plus `building-blocks/` and `services/<service>/`. Later it also holds the Node Lambdas in `lambdas/`. Run `dotnet` commands from `backend/`.
- `frontend/`: `web/` (the SvelteKit app) and `ui-components/` (the Stencil library and the design tokens).
- `infra/`: `local/` holds the Compose stand-ins and the smoke checks. `aws/` holds the CDK app (slice 9).
- `contracts/`: shared API and event contracts.
- `docs/`: requirements and architecture.
- `specs/`: Spec Kit. This path is fixed by Spec Kit.
- Repository root: only `compose.yaml`, the npm workspaces root, `tsconfig.base.json` and dotfiles.

Chosen stack (constitution v1.3.0). The versions were pinned in `specs/001-platform-foundation/research.md` (R1); the full list and the reasons are there.
- **Backend services:** .NET 10 LTS (SDK 10.0.404, runtime 10.0.15) with ASP.NET Core 10, on `aspnet:10.0.15-alpine3.24` images.
  - `backend/global.json` pins `10.0.400` with `rollForward: latestFeature`, so the installed SDK 10.0.401 works.
  - Tests use xUnit v3 (4.0.3) on Microsoft.Testing.Platform.
  - OpenTelemetry .NET 1.20.x and Microsoft.OpenApi 2.13.0. Stay on 2.x: ASP.NET Core 10 requires a version below 3.0.
- **Node.js:** 26 LTS (26.13.1, installed locally with npm 11.9.0) for the infrastructure containers and the Lambdas.
  - The Lambda runtime is `nodejs26.x`, with `nodejs24.x` as the fallback.
  - TypeScript runs through Node's built-in type stripping. Only erasable syntax works: no enums, explicit `.ts` import extensions.
- **UI:** SvelteKit **3** (3.1.1), Svelte 5.57 with runes, and Vite 8.
  - SvelteKit 3 no longer reads `svelte.config.js`. Its configuration goes in `vite.config.ts` through `sveltekit({...})`.
  - The SPA fallback page is `200.html`.
  - The app consumes a Stencil 4.45 library built with `dist-custom-elements`. The library's tests use `@stencil/vitest`, because the Jest runner is deprecated.
  - **Use TypeScript 6.0.x, not 7:** the Svelte toolchain needs TypeScript 6's programmatic API.
- **Identity slice additions** (planned in `specs/002-identity/research.md`, R1):
  - EF Core 10.0.15 with `Npgsql.EntityFrameworkCore.PostgreSQL` 10.0.3. Migrations live in each service and are applied at startup.
  - ASP.NET Core Identity's `PasswordHasher<T>` from the shared framework, set to 210,000 iterations.
  - `Testcontainers.PostgreSql` 4.16.0 for the integration tests. On this machine `dotnet test` needs `DOCKER_HOST=tcp://localhost:2375`, with the WSL daemon also listening there (`specs/002-identity/quickstart.md`, prerequisites).
  - `openapi-typescript` 7.13.0 generates the app's API types from `contracts/openapi/*.yaml`. Don't add `openapi-fetch`: its maintainers are deprecating it.
- **Local infrastructure images:** nginx 1.30.8 (`-otel`), postgres 18.6, DynamoDB Local 3.3.2, ElasticMQ 1.7.1, OTel Collector contrib 0.165.0, Jaeger 2.23.0, Loki 3.7.9 and Grafana 13.3.1.

The authoritative inputs are:
- `docs/requirements/Case Study 2 - TeamPulse.pdf`: the functional and architectural spec
- `docs/requirements/submission.txt`: the list of deliverables to be graded
- `.specify/memory/constitution.md`: non-negotiable project principles. Read it before planning or implementing anything. It overrides this file when they conflict.
- `docs/architecture/system-design.md`: the system-wide architecture, covering service and data ownership, the event catalog, routing, security, observability, the local and AWS mappings, repo layout and the decision log. Every feature spec and plan must be consistent with it. Change its decision log before deviating from it.

## Spec-driven workflow (GitHub Spec Kit v1.4.3)

Development follows Spec Kit. The skills live in `.claude/skills/speckit-*` and are invoked as `/speckit-<name>`.

- **Per-feature flow:** `/speckit-specify`, then `/speckit-clarify` (optional), `/speckit-plan`, `/speckit-tasks`, `/speckit-analyze` (optional) and `/speckit-implement`.
- **Artifacts:** each feature gets `specs/NNN-<slug>/` containing `spec.md`, `plan.md`, `research.md`, `data-model.md`, `contracts/`, `quickstart.md` and `tasks.md`. The `contracts/` folder holds the OpenAPI and event schemas, which double as the API-documentation deliverable.
- **Scripts run in bash** (`--script sh`; Git Bash on Windows). PowerShell 7 isn't installed, so don't switch to the `ps` variants.
- **Git:** the `before_specify` hook creates a numbered feature branch (`NNN-<slug>`) through the git extension. Auto-commit is disabled in `.specify/extensions/git/git-config.yml`. Commit only when the user asks.

The slice order (one `/speckit-specify` per slice) is in section 11 of `docs/architecture/system-design.md`. Canonical API and event contracts live in `contracts/`. Feature plans update those files rather than keeping private copies under `specs/`.

## What is being built: TeamPulse

TeamPulse is an internal corporate wellness and team-engagement platform. Employees build habits and compete in team challenges. The main design constraint is privacy: **managers see only aggregated team trends, never an individual's wellness data.** Every service, API and UI route has to respect this permission boundary.

### Backend microservices (required)

| Service | Responsibility |
|---|---|
| Identity | Employee login, role-based access (employee / manager / admin) |
| Habit | Private and team-shared wellness goals |
| Challenge | Team competitions, leaderboards, badge rules |
| Event Tracking | Activity completion capture and streak updates; persists to RDS |
| Insight | Individual and team analytics (aggregated data in DynamoDB) |
| Notification | Reminders, challenge updates, milestone messages |

**Out of scope:** `submission.txt` mentions a Recommendation microservice and a Recommendations page. Neither is part of the case study, so don't build them, and leave them out of the README, the API docs and the walkthrough.

The submission walkthrough still describes Activities that are marked **missed / done / completed**. Treat these as the activity completion events handled by the Event Tracking Service.

### End-to-end event flow

This flow is the architectural backbone, so keep service boundaries aligned with it:

1. User signs in and joins a challenge, then the frontend shows personal goals and team progress widgets.
2. The Event Tracking Service records an activity completion in **RDS**.
3. The event is published to **EventBridge**.
4. **Lambda** consumers calculate streaks, update badges and trigger challenge progress.
5. Analytics are written to **DynamoDB** and aggregated for team-level reporting.
6. The Notification Service sends reminders and milestones.
7. **CloudWatch** collects logs and metrics from ECS tasks and Lambdas.

Data store split: RDS holds transactional data, and DynamoDB holds high-throughput event and aggregated analytics data.

### Frontend requirements

- **SvelteKit using Svelte 5 runes** (`$state`, `$derived`, `$effect`, `$props`). Don't use legacy Svelte 4 stores or `export let` syntax.
- File-based routes for challenges, personal habits, analytics and admin views, with role-based navigation for employees and managers.
- Reusable **web components** for leaderboard tables, progress rings, progress cards and trend charts, built with **Stencil.js** in a separate component library that the SvelteKit app consumes. Design tokens are defined once in that library, because the PDF calls out central governance of tokens as a trade-off.
- Reactive search and filter controls for activity type, challenge status and date range.
- Deployed as static assets to **S3**, so the frontend must build to a static output (for example `adapter-static`).

### AWS target architecture

- Three VPC tiers: public (ALB), application subnets (ECS services) and private data subnets (RDS, plus DynamoDB access).
- The application tier has two variants, switched by one CDK context value (system design D13):
  - **Production target:** the tier is private and reaches AWS through a NAT Gateway.
  - **Assignment deployment (the one actually deployed):** the tier routes straight to the Internet Gateway and tasks get public IPs. This avoids the NAT Gateway's cost.
  - Security groups are identical in both, so tasks only ever accept traffic from the ALB.
- No Lambda runs inside the VPC (D14).
- ECS with Auto Scaling, and images stored in ECR.
- Secrets in Secrets Manager. Configuration is injected through environment variables, never baked into images.
- Least-privilege IAM role per service, plus Security Groups, NACLs and HTTPS/TLS.
- CloudWatch dashboards and alarms for latency, API failures, auth failures, queue depth and service restarts.

## Deliverables that shape the repo

From `submission.txt`, with the Recommendation items dropped, the repo must eventually contain:
- `README.md` with the architecture overview and microservice interactions
- A **Docker Compose** setup that runs the whole app locally, with step-by-step setup instructions
- OpenAPI/Swagger specs or a Postman collection for every service
- A user walkthrough: register → create Activity → mark missed/done/completed → view analytics
- A network architecture diagram, cloud deployment screenshots and a demo recording

Local Docker Compose stands in for the AWS-managed pieces. The mapping is in section 9.1 of the system design. Don't use LocalStack: since 2026.03 it requires an account auth token, which every grader would need (decision D4).
