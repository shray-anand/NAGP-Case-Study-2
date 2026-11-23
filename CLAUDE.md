# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Repository status

This is a greenfield project with no application code yet. When code is added, update this file with the real build, test and run commands instead of guessing them.

Chosen stack (constitution v1.1.0):
- **Backend services:** .NET (C#) with ASP.NET Core for all six services. Installed SDKs: .NET 10.0.401 and 9.0.312.
- **Lambda functions:** Node.js. Installed locally: Node v26.13.1 and npm 11.9.0. Before pinning a version, check which Node.js runtimes AWS Lambda currently supports.
- **UI:** a SvelteKit app (Svelte 5 runes) that consumes a separate Stencil.js web component library.
- Exact framework versions and libraries are chosen in the first `/speckit-plan` that needs them and recorded here.

The authoritative inputs are:
- `docs/requirements/Case Study 2 - TeamPulse.pdf`: the functional and architectural spec
- `docs/requirements/submission.txt`: the list of deliverables to be graded
- `.specify/memory/constitution.md`: non-negotiable project principles. Read it before planning or implementing anything. It overrides this file when they conflict.

## Spec-driven workflow (GitHub Spec Kit v1.4.3)

Development follows Spec Kit. The skills live in `.claude/skills/speckit-*` and are invoked as `/speckit-<name>`.

- **Per-feature flow:** `/speckit-specify`, then `/speckit-clarify` (optional), `/speckit-plan`, `/speckit-tasks`, `/speckit-analyze` (optional) and `/speckit-implement`.
- **Artifacts:** each feature gets `specs/NNN-<slug>/` containing `spec.md`, `plan.md`, `research.md`, `data-model.md`, `contracts/`, `quickstart.md` and `tasks.md`. The `contracts/` folder holds the OpenAPI and event schemas, which double as the API-documentation deliverable.
- **Scripts run in bash** (`--script sh`; Git Bash on Windows). PowerShell 7 isn't installed, so don't switch to the `ps` variants.
- **Git:** the `before_specify` hook creates a numbered feature branch (`NNN-<slug>`) through the git extension. Auto-commit is disabled in `.specify/extensions/git/git-config.yml`. Commit only when the user asks.

Planned slice order (one `/speckit-specify` per slice):
1. Foundation: Docker Compose skeleton, Identity service (login, roles, JWT) and the SvelteKit shell with role-based navigation
2. Habits and activity tracking (Habit plus Event Tracking, writing to RDS)
3. Event pipeline: publish to the event bus, Lambda consumers for streaks and badges, and local stand-ins
4. Challenges and leaderboards
5. Insights: individual and aggregated team analytics in DynamoDB, plus the manager view
6. Notifications
7. AWS infrastructure and deployment (VPC tiers, ALB, ECS/ECR, S3, Secrets Manager, IAM, CloudWatch)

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

- Three VPC tiers: public (ALB), private application subnets (ECS services) and private data subnets (RDS, plus DynamoDB access).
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

Local Docker Compose has to stand in for the AWS-managed pieces (EventBridge, Lambda, DynamoDB, RDS). Choose local equivalents, such as a local DynamoDB, Postgres or MySQL, and a local event bus or LocalStack, so that the end-to-end flow above can be run without AWS.
