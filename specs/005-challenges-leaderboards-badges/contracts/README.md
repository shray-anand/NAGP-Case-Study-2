# Contracts: Challenges, Leaderboards and Badges

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This folder points to them and adds the interfaces that exist only
for this slice.

## Canonical files changed by this slice

| File | What changes | When | Verified by |
|---|---|---|---|
| [`contracts/openapi/challenge.yaml`](../../../contracts/openapi/challenge.yaml) | The service's eight operations (research R4), the `Today` parameter, the challenge, enrollment, progress, leaderboard and badge schemas, and the `HasParticipants`, `JoinClosed` and `ProgressUnavailable` responses | Phase 1 (done) | Challenge's conformance test (paths, operations, status codes, security), `ContractSchema` on every response body, app type generation |
| [`contracts/events/challenge-joined.schema.json`](../../../contracts/events/challenge-joined.schema.json) | New. Adds `joinedOn` to the catalog's fields (research R10) | Phase 1 (done) | Challenge's outbox tests (`EventAssertions`), the processor's input check, the `challenges` smoke check |
| [`contracts/events/challenge-progress-updated.schema.json`](../../../contracts/events/challenge-progress-updated.schema.json) | New. Adds `participants` (research R10) | Phase 1 (done) | The processor's tests check every published envelope against it and `envelope.schema.json` |
| [`contracts/events/badge-awarded.schema.json`](../../../contracts/events/badge-awarded.schema.json) | New | Phase 1 (done) | As above |
| [`contracts/events/routing.json`](../../../contracts/events/routing.json) | Four rules targeting `challenge-processor` ([data model](../data-model.md) section 15) | With the task that registers `challenge-processor` in the dispatcher (research R11) | The dispatcher's routing and startup tests, the `challenges` smoke check |

**Unchanged:** `envelope.schema.json`, `routing.schema.json`, and the schemas the processor
consumes (`activity-logged`, `streak-updated`, `habit-completed`).

**Pending operations:** until each operation is implemented, Challenge's conformance test lists
its operation ID in `PendingOperationIds`, so the build stays green with the contract committed
first (Principle III). Each implementing task removes its ID.

## Operations at a glance

Every operation needs a signed-in caller. None takes a user identifier, and no response carries
one.

| Operation | Who | Success | Errors |
|---|---|---|---|
| `GET /api/challenges?today=&status=&activityType=&from=&to=&joined=&page=&pageSize=` | any role | 200 `ChallengePage` | 400, 401 |
| `POST /api/challenges?today=` | admin | 201 `Challenge` | 400, 401, 403 |
| `GET /api/challenges/{challengeId}?today=` | any role | 200 `Challenge` | 400, 401, 404 |
| `DELETE /api/challenges/{challengeId}` | admin | 204 | 401, 403, 404, 409 (`HasParticipants`) |
| `PUT /api/challenges/{challengeId}/enrollment?today=` | any role | 201 joined, 200 already joined (`Enrollment`) | 400, 401, 404, 409 (`JoinClosed`) |
| `GET /api/challenges/{challengeId}/progress` | any role | 200 `Progress` (zeros when not joined or not processed) | 401, 503 |
| `GET /api/challenges/{challengeId}/leaderboard?today=` | any role | 200 `Leaderboard` | 400, 401, 404, 503 |
| `GET /api/challenges/badges` | any role | 200 `BadgeCollection` | 401, 503 |

## Events at a glance

| `detail-type` | `source` | Published when | Routed to (after this slice) |
|---|---|---|---|
| `ChallengeJoined` | `teampulse.challenge` | A member joins (outbox) | `challenge-processor` |
| `ActivityLogged` | `teampulse.tracking` | As slice 4 | `streak-processor`, `challenge-processor` |
| `StreakUpdated` | `teampulse.tracking` | As slice 5 | `challenge-processor` |
| `HabitCompleted` | `teampulse.habit` | As slice 4 | `challenge-processor` |
| `ChallengeProgressUpdated` | `teampulse.challenge` | A team standing changed | Nothing yet (slice 8) |
| `BadgeAwarded` | `teampulse.challenge` | A badge was awarded | Nothing yet (slice 8) |
| `HabitCreated`, `HabitArchived` | `teampulse.habit` | As slice 4 | Nothing yet (slice 8) |

Payload fields and rules: [data model](../data-model.md) section 14.

## Interfaces specific to this slice

- [consumer-module.md](consumer-module.md): the change to slice 5's shared consumer module (empty
  results commit nothing).
- [ui-components.md](ui-components.md): `tp-leaderboard`, `tp-progress-card` and `tp-badge`, and
  their tokens.
- [web-routes.md](web-routes.md): the challenge, badge and administration pages, the dashboard
  section, navigation and the API client.
