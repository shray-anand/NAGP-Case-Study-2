# Contracts: Platform Foundation

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder,
as CLAUDE.md and system design section 10 require. This folder points to them and adds the
interfaces that exist only for this slice.

## Canonical files created or changed by this slice

| File | What it defines | Verified by |
|---|---|---|
| [`contracts/openapi/identity.yaml`](../../../contracts/openapi/identity.yaml) | Identity API skeleton: auth scheme, `Problem`, standard error responses. No paths yet | Identity contract test |
| [`contracts/openapi/habit.yaml`](../../../contracts/openapi/habit.yaml) | Habit API skeleton | Habit contract test |
| [`contracts/openapi/tracking.yaml`](../../../contracts/openapi/tracking.yaml) | Event Tracking API skeleton | Tracking contract test |
| [`contracts/openapi/challenge.yaml`](../../../contracts/openapi/challenge.yaml) | Challenge API skeleton | Challenge contract test |
| [`contracts/openapi/insight.yaml`](../../../contracts/openapi/insight.yaml) | Insight API skeleton | Insight contract test |
| [`contracts/events/envelope.schema.json`](../../../contracts/events/envelope.schema.json) | Event envelope (data model section 5) | Dispatcher schema test (T065). Publishers are checked against it from slice 4 |
| [`contracts/events/routing.schema.json`](../../../contracts/events/routing.schema.json) | Routing rule format (data model section 6) | Dispatcher startup and tests |
| [`contracts/events/routing.json`](../../../contracts/events/routing.json) | The rules, empty in this slice | Dispatcher startup |

Notification has no public route, so it has no OpenAPI contract.

**What a contract test checks:**
- **Comparison:** each service's generated API description at `<prefix>/openapi/v1.json` is
  compared with its YAML file. The set of paths, the operations, and each operation's response
  status codes and security requirements must match.
- **Skeletons:** the five skeletons have no paths yet, so in this slice the test proves that
  the comparison mechanism works.

## Interfaces specific to this slice

- [gateway-routing.md](gateway-routing.md): local gateway routes, error mapping and correlation
  handling.
- [event-dispatcher-putevents.md](event-dispatcher-putevents.md): the subset of EventBridge
  `PutEvents` that the local stand-in accepts.
- [ui-components.md](ui-components.md): the component library's public surface, which is the
  design-token stylesheet and `tp-progress-ring`.
