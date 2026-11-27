# Quickstart: Identity

These runnable checks prove that the slice works end to end. Each one names the requirement,
user story or success criterion it covers. The README's sign-in, registration and
administration sections are the user-facing version of steps 2–6.

The commands run from the repository root. On this machine Docker runs in WSL, so run
`docker compose …` from a WSL shell in `/mnt/c/Playground/NAGP/case-study-1` (CLAUDE.md). On
Windows PowerShell, type `curl.exe` instead of `curl`.

Shapes and status codes are defined in
[`contracts/openapi/identity.yaml`](../../contracts/openapi/identity.yaml), and the rules in
[data-model.md](data-model.md). This guide doesn't repeat them.

## Prerequisites

- **Evaluators:** as slice 2. Docker only.
- **Developers:** as slice 2, plus Docker reachable from the test runner for the Identity
  integration tests (research R13).
  - **Docker Desktop or Linux:** nothing to do.
  - **Docker Engine inside WSL, with no Windows Docker CLI** (this machine): once, add
    `"hosts": ["unix:///var/run/docker.sock", "tcp://127.0.0.1:2375"]` to `/etc/docker/daemon.json`
    in WSL. If systemd's `docker.service` passes `-H fd://`, also remove that flag with a drop-in.
    Restart Docker, then set `DOCKER_HOST=tcp://localhost:2375` in the Windows user environment.
    The daemon listens only on loopback.

## 1. Start or upgrade the stack (FR-028, FR-030, FR-041)

```bash
docker compose up -d --wait --build
docker compose logs identity | grep -E 'initial_admin_created|Migrat'
```

**Expected:**
- Every container is healthy.
- **Fresh install:** the Identity log shows the migrations, then one `initial_admin_created`
  entry with a `userId` and no email address.
- **Install upgraded from slice 2** (the secret set already exists):
  - `docker compose logs secrets-init` shows that the missing secret was added.
  - Identity creates the administrator.
  - The existing secrets are unchanged, so the other services keep working.

## 2. Sign in as the initial administrator (US1-1, US1-2, FR-029)

```bash
docker compose exec identity cat /run/secrets/teampulse/InitialAdmin__Password; echo
```

1. Open `http://localhost:8080`. The app sends you to `/signin?returnTo=%2F` (US1-7).
2. Sign in as `admin@teampulse.local` with the password above.

**Expected:**
- **Dashboard:** shows "Administrator", the `admin` role and the team "Administration".
- **Navigation:** shows Home and Administration (US1-8).
- **Typing the email address** as ` Admin@TeamPulse.local ` also works (the email edge case).

## 3. Teams (US2)

1. In **Administration → Teams**, the list already contains "Administration" with 1 member (US2-4).
2. Create "Platform Engineering" and then "Finance".

**Expected:**
- Both appear with 0 members (US2-1).
- Creating ` platform engineering ` fails with "A team with this name already exists." (US2-2).
- An empty name or a 61-character name shows a message under the field, not a server error.

## 4. Register an employee (US3, SC-001)

Sign out. Then go to **Register**, enter an email address, a display name and a 12-character
password, pick "Platform Engineering", and submit.

**Expected:**
- **Success:** you land on the dashboard as an employee of Platform Engineering. The
  navigation shows only Home. Sign out, then sign back in with the same credentials (US3-1).
- **Reused email address:** registering the same address again in another case fails, and the
  message reveals nothing about the existing account (US3-2).
- **11-character password:** the message states the rule, and no account is created (US3-3).
- **Role in the body:** this request still creates an employee (US3-4). Use the team ID from
  `curl http://localhost:8080/api/identity/teams`:
  ```bash
  curl -s -X POST http://localhost:8080/api/identity/registrations \
    -H 'Content-Type: application/json' \
    -d '{"email":"eve@corp.test","displayName":"Eve","password":"correct horse battery","teamId":"<id>","role":"admin"}'
  ```
  Decode the returned token's payload: `role` is `employee`.

## 5. Roles, managed teams and deactivation (US4, SC-002)

As the administrator, open **Administration → Users**.

1. Filter by team "Platform Engineering". The URL query changes, and only that team's users are
   listed (US4-1).
2. Make the employee from step 4 a manager of "Finance". The page notes that the change applies
   at the user's next sign-in.
3. Sign in as that user. The session's token carries `role: manager` and
   `managed_team_id` = Finance's ID (US4-2).

**Expected:**
- **Manager without a team:** making someone a manager with no team selected is refused with a
  field message (US4-3).
- **Back to employee:** the managed team is cleared (US4-4).
- **Deactivated:** the user can't sign in and sees the generic message. After reactivation they
  can (US4-6).
- **Last administrator:** demoting or deactivating the only active administrator is refused
  with "The platform must keep at least one active administrator." (US4-7).
- **Timing:** steps 2–6 take under 5 minutes with the README (SC-002).

## 6. Sessions in the app (US1-5, US1-6, FR-031, FR-035)

- **Return path:** open `http://localhost:8080/admin/users?role=manager` while signed out. After
  signing in, you land back on that exact URL.
- **Sign-out:** sign out, then press Back. The sign-in page shows again, not the protected page.
- **Unauthenticated response:** in the browser devtools, replace the stored session's
  `accessToken` with a garbage value (`sessionStorage` key `teampulse.session`), then navigate
  to Administration → Users. The API's 401 sends you to sign-in with `returnTo` set.
- **Open redirect:** `http://localhost:8080/signin?returnTo=//evil.example` lands on `/` after
  sign-in.

## 7. Sign-in protection (FR-012 to FR-014, US1-4)

```bash
for i in 1 2 3 4 5 6; do
  curl -s -o /dev/null -w '%{http_code}\n' -X POST http://localhost:8080/api/identity/sessions \
    -H 'Content-Type: application/json' -d '{"email":"admin@teampulse.local","password":"wrong-password-123"}'
done
```

**Expected:**
- Six `401` responses with identical bodies, apart from `correlationId` and `traceId`.
- The **correct** password from the same client now also gets `401` for 15 minutes.
- **Signing in from another client address still works.** Through the gateway, the client
  address is the caller's address, so use another machine or a browser on another network
  interface. The integration test `ThrottleTests` covers this exactly.
- **Logs:** Grafana Explore (Loki) shows six `auth_failed` entries for `service_name="identity"`:
  five with `reason=invalid_credentials` and one with `reason=throttled`, all with the same
  `attemptKey`. None contains the email address or the password (SC-008, FR-039).

## 8. Smoke checks (SC-003, SC-007)

```bash
docker compose run --rm smoke identity
docker compose run --rm smoke signin-load
docker compose run --rm smoke            # all, including identity
```

**Expected:**
- **`identity`:** every step prints `PASS`. It covers:
  - signing in as the administrator
  - the `Smoke Checks` team
  - registering a new user
  - the employee getting 403 from `/admin/users`
  - promoting the user to manager, and the new claims after the next sign-in
  - the generic failure body
  - a Loki search that finds none of the run's email addresses, passwords or tokens
- **`signin-load`:** reports the p95 of 50 sign-ins at once. It passes under 2 s (SC-003).

## 9. Automated tests (FR-037, FR-038, SC-004 to SC-008)

```bash
cd backend && dotnet build && dotnet test
cd .. && npm run build && npm run lint && npm test
```

**Expected:** every suite passes. The Identity project runs:
- **Contract:** `ConformanceTests` against the new `identity.yaml`, including `security: []` on
  the three anonymous operations. Every response body the integration tests receive is also
  checked against its schema in the contract (`ContractSchema`).
- **Authorization:** `AdminAuthorizationMatrixTests` over every `/admin` endpoint, with employee
  and manager tokens (SC-005).
- **Cross-service acceptance:** `CrossServiceAcceptanceTests`, which checks a token issued by
  Identity on a host that has only the public key, with Identity stopped (SC-004).
- **Timing:** `TimingTests`, where the unknown-email and wrong-password medians differ by less
  than 20% (SC-006).
- **Log privacy and signal counts:** every test class's captured logs are scanned for the
  sensitive values it used, plus `LogPrivacyTests` and the auth-failure count assertions
  (SC-007, SC-008).
- **The rest:** throttle, initial administrator, last administrator and validation tests.

The app's Vitest suite covers the session module, the guards, the return-path check, the
navigation per role and the form error mapping.

## 10. Startup failures (spec edge case, FR-010)

The key-per-file provider reads files after the environment, so emptying the variable isn't
enough. Instead, run the image with Habit's secret volume, which holds a public key but no
private key:

```bash
docker run --rm -e Auth__Issuer=teampulse-identity -e Auth__Audience=teampulse-api \
  -v teampulse_secrets-habit:/run/secrets/teampulse:ro teampulse-identity:local; echo "exit=$?"
```

**Expected:**
- The container exits with code 1.
- The log names `Auth__PrivateKeyPem` and contains no key material.
- A valid key that doesn't match `Auth__PublicKeyPem` gives a "keys don't match" error. A unit
  test covers this case.

## 11. Reset (spec edge case: restart and reset)

```bash
docker compose restart identity          # the password is unchanged; no new initial_admin_created
docker compose down -v && docker compose up -d --wait
```

**Expected:** after the full reset, step 2's command prints a new password, and a new
`initial_admin_created` entry appears.
