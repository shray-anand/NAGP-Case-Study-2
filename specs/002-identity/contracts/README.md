# Contracts: Identity

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This folder points to them and adds the one interface that exists
only for this slice.

## Canonical files changed by this slice

| File | What changes | Verified by |
|---|---|---|
| [`contracts/openapi/identity.yaml`](../../../contracts/openapi/identity.yaml) | From an empty skeleton to the nine Identity operations (research R9). Three are anonymous and declare `security: []`. Everything under `/api/identity/admin` requires `admin`. Adds the `ValidationProblem` schema and the `ValidationFailed` and `Conflict` responses | Identity contract test (paths, operations, status codes, per-operation security). App type generation (research R12) |

No event contract changes: Identity publishes no events (FR-040).

## Operations at a glance

| Operation | Access | Success | Errors |
|---|---|---|---|
| `POST /api/identity/sessions` | anonymous | 200 `Session` | 400, 401 (generic) |
| `POST /api/identity/registrations` | anonymous | 201 `Session` | 400, 409 |
| `GET /api/identity/teams` | anonymous | 200 `TeamPage` | 400 |
| `GET /api/identity/me` | any role | 200 `Account` | 401 |
| `GET /api/identity/admin/teams` | admin | 200 `AdminTeamPage` | 400, 401, 403 |
| `POST /api/identity/admin/teams` | admin | 201 `AdminTeam` | 400, 401, 403, 409 |
| `GET /api/identity/admin/users` | admin | 200 `AdminUserPage` | 400, 401, 403 |
| `PUT /api/identity/admin/users/{userId}/role` | admin | 200 `AdminUser` | 400, 401, 403, 404, 409 |
| `PUT /api/identity/admin/users/{userId}/status` | admin | 200 `AdminUser` | 400, 401, 403, 404, 409 |

The `Session` token's claims are slice 2's `AccessTokenClaims`
([data model section 1](../../001-platform-foundation/data-model.md)), unchanged.

## Interface specific to this slice

- [web-routes.md](web-routes.md): the app routes this slice adds, who can open them, and how
  the app treats sessions.
