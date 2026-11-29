# Contracts: Habits and Activity Logging

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This folder points to them and adds the interfaces that exist only
for this slice.

## Canonical files changed by this slice

| File | What changes | Verified by |
|---|---|---|
| [`contracts/openapi/habit.yaml`](../../../contracts/openapi/habit.yaml) | From an empty skeleton to six Habit operations (research R8). Holds the **canonical** `ActivityType` list (FR-002). Adds `ValidationProblem` and the `ValidationFailed`, `Conflict` and `NotOwner` responses | Habit contract test (paths, operations, status codes, security) and `ContractSchema` on every response body. App type generation |
| [`contracts/openapi/tracking.yaml`](../../../contracts/openapi/tracking.yaml) | From an empty skeleton to two Event Tracking operations (research R11). Adds the `HabitNotActive` (`409`) and `HabitUnavailable` (`503`) responses | Tracking contract test and `ContractSchema`. App type generation |
| [`contracts/events/habit-created.schema.json`](../../../contracts/events/habit-created.schema.json) | New. `data` of `HabitCreated` | Habit event contract tests (research R15) |
| [`contracts/events/habit-archived.schema.json`](../../../contracts/events/habit-archived.schema.json) | New. `data` of `HabitArchived` | Habit event contract tests |
| [`contracts/events/habit-completed.schema.json`](../../../contracts/events/habit-completed.schema.json) | New. `data` of `HabitCompleted` | Habit event contract tests |
| [`contracts/events/activity-logged.schema.json`](../../../contracts/events/activity-logged.schema.json) | New. `data` of `ActivityLogged` | Tracking event contract tests |

**Unchanged:**
- **`envelope.schema.json`:** every event in this slice uses it as it is.
- **`routing.json`:** stays empty. The routing rules arrive with their consumers in slice 5.

Every event schema carries `x-source`, `x-detail-type` and `x-schema-version` (research R6).

## Operations at a glance

Every operation needs a signed-in caller of any role. None takes a user identifier.

| Operation | Success | Errors |
|---|---|---|
| `GET /api/habits` | 200 `HabitPage` | 400, 401 |
| `POST /api/habits` | 201 `Habit` | 400, 401, 409 |
| `GET /api/habits/team` | 200 `TeamHabitPage` | 400, 401 |
| `GET /api/habits/{habitId}` | 200 `Habit` | 401, 404 |
| `PUT /api/habits/{habitId}` | 200 `Habit` | 400, 401, 403, 404, 409 |
| `PUT /api/habits/{habitId}/status` | 200 `Habit` | 400, 401, 403, 404, 409 |
| `PUT /api/tracking/habits/{habitId}/entries/{activityDate}` | 201 or 200 `ActivityEntry` | 400, 401, 403, 404, 409, 503 |
| `GET /api/tracking/entries` | 200 `ActivityEntryPage` | 400, 401 |

## Events at a glance

| `detail-type` | `source` | Published when |
|---|---|---|
| `HabitCreated` | `teampulse.habit` | `POST /api/habits` succeeds |
| `HabitCompleted` | `teampulse.habit` | `PUT …/status` moves active → completed |
| `HabitArchived` | `teampulse.habit` | `PUT …/status` moves active or completed → archived |
| `ActivityLogged` | `teampulse.tracking` | `PUT …/entries/{activityDate}` creates an entry or changes its status |

Payload fields and rules: [data model](../data-model.md) section 5.

## Interfaces specific to this slice

- [web-routes.md](web-routes.md): the app routes and navigation this slice adds.
- [ui-components.md](ui-components.md): the two new library components and their tokens.
- [dispatcher-local-events.md](dispatcher-local-events.md): the local event-dispatcher's
  read-only inspection endpoint, used by the smoke checks.
