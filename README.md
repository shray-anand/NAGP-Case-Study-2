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
| [`backend/`](backend/) | The .NET solution: the shared `building-blocks` libraries (`TeamPulse.BuildingBlocks`, and `TeamPulse.BuildingBlocks.Persistence` for the services with a Postgres database) and the six services, each with its tests and Dockerfile |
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
API descriptions, correlation IDs, database isolation, the event bus stand-in, and the identity
walkthrough: signing in, teams, registration, roles, and a search of the logs for any password,
email address or session token.

`docker compose run --rm smoke signin-load` also signs in 50 times at once and reports the 95th
percentile time. It isn't part of the default run.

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

## Use it

### Signing in

Open <http://localhost:8080>. Without a session the app sends you to the sign-in page, and after
you sign in it takes you back to the page you asked for.

The platform starts with one administrator:

- **Email address:** `admin@teampulse.local`
- **Password:** generated on first start and different on every installation. Print it with:

  ```bash
  docker compose exec identity cat /run/secrets/teampulse/InitialAdmin__Password; echo
  ```

  Restarts keep it. `docker compose down -v` deletes it, and the next start generates a new one.

The email address is compared ignoring letter case and surrounding spaces.

**Sessions** last 60 minutes and aren't renewed: when one ends, the app sends you to sign in
again. **Sign out** in the header ends the session in this browser tab. Closing the tab ends it
too.

**Failed sign-ins** all get the same message, whatever the cause: an unknown email address, a
wrong password or a deactivated account. After 5 failures for one email address from one client
address within 15 minutes, that address pair is blocked for 15 minutes, even with the right
password. Other client addresses can still sign in to the account.

### Registering

Anyone can register as an employee of an existing team. A team must exist first: on a new
installation, sign in as the administrator and create one (see **Administration** below).

1. Open <http://localhost:8080/register>, or follow **Register** on the sign-in page.
2. Enter your email address, a display name and a password, and pick your team.
3. Submit. You're signed in straight away, as an employee of that team.

**Password rule:** 12 to 128 characters, nothing else. Spaces count, and a few unrelated words
make a strong password. An email address can have only one account; the check ignores letter case
and surrounding spaces.

Registration always creates an employee. Only an administrator can give someone another role.

### Administration

Administrators see **Administration** in the navigation. It has two pages:

| Page | What you can do |
|---|---|
| **Teams** (`/admin/teams`) | List the teams with their number of active members, and create a team. Team names are unique, ignoring letter case and surrounding spaces. Teams can't be renamed or deleted |
| **Users** (`/admin/users`) | List accounts, filtered by team, role and status. The filters are in the address, so a filtered view can be bookmarked. Change a role, choose the team a manager views, and deactivate or reactivate an account |

**Roles:**

| Role | Can |
|---|---|
| `employee` | Use the app for themselves |
| `manager` | As an employee, plus see aggregated trends for the one team they manage (from a later release). Making someone a manager requires choosing that team |
| `admin` | As an employee, plus everything under Administration |

Changing a user away from `manager` clears the team they managed.

**Deactivated** accounts can't sign in; they get the same message as a wrong password.
Reactivating restores access with the same password.

**When changes apply:** at the user's next sign-in. A session issued before the change keeps its
old role until it expires, at most 60 minutes later.

**The last administrator:** the platform always keeps at least one active administrator. Demoting
or deactivating the only one is refused. An administrator can step down once another active
administrator exists.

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
