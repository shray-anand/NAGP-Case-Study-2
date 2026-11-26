# TeamPulse

TeamPulse is an internal wellness and team-engagement platform. Employees build habits and take
part in team challenges. Managers only ever see aggregated team trends, never an individual's
wellness data.

The system is six .NET services behind a gateway, a SvelteKit single-page app built on a Stencil
component library, and event-driven processing. The full design is in
[docs/architecture/system-design.md](docs/architecture/system-design.md).

## Repository layout

| Folder | Contents |
|---|---|
| [`backend/`](backend/) | The .NET solution: the shared `building-blocks` library and the six services, each with its tests and Dockerfile |
| [`frontend/`](frontend/) | The SvelteKit app (`web`) and the Stencil component library with the design tokens (`ui-components`) |
| [`infra/`](infra/) | Infrastructure. `infra/local/` holds the local stand-ins for AWS and the smoke checks |
| [`contracts/`](contracts/) | The OpenAPI and event contracts, shared by the backend and the frontend |
| [`docs/`](docs/) | Requirements and architecture |
| [`specs/`](specs/) | Feature specifications, plans and tasks |

## Run it locally

The whole platform runs with Docker alone. You don't need an AWS account, the .NET SDK or Node.js.

### Prerequisites

- **Docker:** a current Docker Desktop, or Docker Engine with the Compose plugin (the
  `docker compose` command, not the old `docker-compose`).
  - Docker Engine inside WSL on Windows works too. Run every `docker compose` command from a WSL
    shell in the repository folder.
  - Check your setup with `docker version` and `docker compose version`.
- **Memory:** at least 4 GB available to Docker.
- **Ports:** `8080` (the app) and `3000` (Grafana) free on your machine.

### Start

```bash
docker compose up -d --wait
```

The first start builds the images and downloads the base images, which takes several minutes.
Later starts take well under three minutes. The command returns once every component reports
healthy.

On first start, the `secrets-init` container generates every password and the token-signing key
pair into a local Docker volume. No secret is stored in the repository or in an image.

### Check it

```bash
docker compose run --rm smoke
```

Every line should read `PASS`. The checks cover every component's health, gateway routing, the
API descriptions, correlation IDs, database isolation and the event bus stand-in.

### Local addresses

| Address | What |
|---|---|
| <http://localhost:8080> | The app. Every API is under `/api/...` on the same address |
| <http://localhost:3000> | Grafana: logs (Loki) and traces (Jaeger), under **Explore** |

Both are bound to `127.0.0.1`, so they're reachable from your machine only.

Each service's API description is at `http://localhost:8080/api/<service>/openapi/v1.json`,
where `<service>` is `identity`, `habits`, `tracking`, `challenges` or `insights`. The same
contracts are in [`contracts/openapi/`](contracts/openapi/).

### Stop and reset

| Command | Effect |
|---|---|
| `docker compose stop` | Stops everything. Data and secrets are kept |
| `docker compose down` | Removes the containers. Data and secrets are kept |
| `docker compose down -v` | Removes the containers **and all data and secrets**. The next start generates a fresh set |

### Settings

The defaults need no configuration. To change them, copy `.env.example` to `.env` and edit it:

| Setting | Default | Purpose |
|---|---|---|
| `GATEWAY_PORT` | `8080` | Host port of the app |
| `GRAFANA_PORT` | `3000` | Host port of Grafana |
| `LOG_LEVEL` | `Information` | Log level of every service |

### Troubleshooting

| Problem | Fix |
|---|---|
| `port is already allocated` or `address already in use` | Another program uses port 8080 or 3000. Set `GATEWAY_PORT` or `GRAFANA_PORT` in `.env`, for example `GATEWAY_PORT=8081`, and start again |
| `Cannot connect to the Docker daemon` | Docker isn't running. Start Docker Desktop, or the Docker service in WSL or Linux, and try again |
| The app stops responding after the telemetry stack was stopped | The gateway exits if it starts or restarts while `otel-collector` is stopped, because it can't resolve the collector's address. Run `docker compose start otel-collector`, then `docker compose up -d gateway` |
| Gateway entries stop appearing in Grafana after the collector was recreated | The gateway resolves the collector's address only when it starts. Run `docker compose restart gateway` |
| `docker compose up --wait` reports a container as unhealthy | Run `docker compose logs <name>` to see why. On a slow machine, run `docker compose up -d --wait` again: Grafana's first start can take a few minutes |

## Develop

Developers also need the .NET SDK pinned in [`backend/global.json`](backend/global.json) and the
Node.js version in [`.nvmrc`](.nvmrc).

```bash
# .NET: run from backend/
cd backend && dotnet test

# Node workspaces: run from the repository root
npm ci
npm run build
npm run lint
npm test
```

The component library has a preview page: run `npm run start -w @teampulse/ui-components` and open
<http://localhost:3333>.
