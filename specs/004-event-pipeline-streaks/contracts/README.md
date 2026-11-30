# Contracts: Event Pipeline and Streaks

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This folder points to them and adds the interfaces that exist only
for this slice.

## Canonical files changed by this slice

| File | What changes | Verified by |
|---|---|---|
| [`contracts/openapi/tracking.yaml`](../../../contracts/openapi/tracking.yaml) | Two streak read operations, `getStreak` and `listStreaks` (research R8). Adds the `Today` parameter, the `Streak` and `StreakPage` schemas, and the `StreaksUnavailable` (`503`) response | Tracking contract test (paths, operations, status codes, security) and `ContractSchema` on every response body. App type generation |
| [`contracts/events/streak-updated.schema.json`](../../../contracts/events/streak-updated.schema.json) | New. `data` of `StreakUpdated`, with the meaning of `currentStreak` spelled out (research R7) | The streak processor's tests check every published envelope against it and `envelope.schema.json` |
| [`contracts/events/routing.json`](../../../contracts/events/routing.json) | The first rule: `activity-logged-to-streak-processor` (FR-002) | The dispatcher's routing tests. The `streaks` smoke check |

**Unchanged:**
- **`envelope.schema.json`:** every event uses it as it is.
- **`activity-logged.schema.json`:** the streak processor consumes it as slice 4 defined it. The
  time of a change is the envelope's `occurredAt`.
- **`routing.schema.json`:** the rule fits the existing format. Retry policy is deployment
  configuration (async invoke config in AWS, the dispatcher's settings locally), not routing.

Until the dispatcher learns to deliver (tasks), its existing test that expects an empty
`routing.json` fails. This is the contract-first order the constitution asks for (Principle III).

## Operations at a glance

Every operation needs a signed-in caller of any role. None takes a user identifier.

| Operation | Success | Errors |
|---|---|---|
| `GET /api/tracking/habits/{habitId}/streak?today=` | 200 `Streak` (zeros for no data, an unknown habit, or someone else's habit) | 400, 401, 503 |
| `GET /api/tracking/streaks?today=&page=&pageSize=` | 200 `StreakPage` | 400, 401, 503 |

There is no `403` or `404` on either operation, by design (FR-021, research R8).

## Events at a glance

| `detail-type` | `source` | Published when | Routed to (this slice) |
|---|---|---|---|
| `ActivityLogged` | `teampulse.tracking` | As slice 4 | `streak-processor` |
| `StreakUpdated` | `teampulse.tracking` | `streak-processor` processed a change that altered the current or longest streak | Nothing yet (slices 6 to 8) |
| `HabitCreated`, `HabitCompleted`, `HabitArchived` | `teampulse.habit` | As slice 4 | Nothing yet |

Payload fields and rules: [data model](../data-model.md) section 5.

## Interfaces specific to this slice

- [dispatcher-delivery.md](dispatcher-delivery.md): how the local dispatcher invokes a Lambda,
  retries it and dead-letters, and the read-only `GET /_local/dead-letters`.
- [consumer-module.md](consumer-module.md): the shared consumer module's API, which the consumers
  in slices 6 to 8 also use.
- [ui-components.md](ui-components.md): the new `tp-streak` component, its tokens, and the
  `streak` slot on `tp-habit-card`.
- [web-routes.md](web-routes.md): where the app shows streaks, and how it refreshes them.
