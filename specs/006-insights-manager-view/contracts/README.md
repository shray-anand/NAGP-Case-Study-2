# Contracts: Insights and the Manager View

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This folder points to them and adds the interfaces that exist only
for this slice.

## Canonical files changed by this slice

| File | What changes | When | Verified by |
|---|---|---|---|
| [`contracts/openapi/insight.yaml`](../../../contracts/openapi/insight.yaml) | The service's two operations (research R9), the `Today`, `From`, `To` and `ActivityTypeFilter` parameters, the member and team analytics schemas (a shown team figure needs `contributors >= 3`; a withheld one is all `null`), and the `TeamNotAllowed` and `AnalyticsUnavailable` responses | Phase 1 (done) | Insight's conformance test (paths, operations, status codes, security), `ContractSchema` on every response body, app type generation |
| [`contracts/events/routing.json`](../../../contracts/events/routing.json) | Three rules targeting `analytics-aggregator` ([data model](../data-model.md) section 11) | With the task that registers `analytics-aggregator` in the dispatcher (research R11) | The dispatcher's routing and startup tests, the `insights` smoke check |

**Unchanged:** every event schema. The aggregator consumes `activity-logged`, `streak-updated` and
`habit-completed` as they are (research R5) and publishes nothing. `envelope.schema.json` and
`routing.schema.json` are unchanged.

**Pending operations:** Insight's conformance test lists `getMyAnalytics` and `getTeamAnalytics` in
`PendingOperationIds` (Phase 1, done), so the build stays green with the contract committed first
(Principle III). Each implementing task removes its ID.

## Operations at a glance

Every operation needs a signed-in caller. None takes a user identifier, and no response carries
one.

| Operation | Who | Success | Errors |
|---|---|---|---|
| `GET /api/insights/me?today=&from=&to=&activityType=` | any role, own data only | 200 `MemberAnalytics` | 400, 401, 503 |
| `GET /api/insights/teams/{teamId}?today=&from=&to=&activityType=` | the team's members, its managers, administrators | 200 `TeamAnalytics` | 400, 401, 403 (`TeamNotAllowed`), 404, 503 |

## Events at a glance

| `detail-type` | `source` | Routed to (after this slice) |
|---|---|---|
| `ActivityLogged` | `teampulse.tracking` | `streak-processor`, `challenge-processor`, `analytics-aggregator` |
| `StreakUpdated` | `teampulse.tracking` | `challenge-processor`, `analytics-aggregator` |
| `HabitCompleted` | `teampulse.habit` | `challenge-processor`, `analytics-aggregator` |
| `ChallengeJoined` | `teampulse.challenge` | `challenge-processor` |
| `ChallengeProgressUpdated`, `BadgeAwarded`, `HabitCreated`, `HabitArchived` | – | Nothing yet (slice 8) |

## Interfaces specific to this slice

- **The shared consumer module:** no change. The aggregator uses slice 5's contract with slice 6's
  amendment, and names its second table in its own writes (research R3).
- [ui-components.md](ui-components.md): `tp-trend-chart` and its tokens.
- [web-routes.md](web-routes.md): `/analytics`, `/manager`, navigation and the API client.
