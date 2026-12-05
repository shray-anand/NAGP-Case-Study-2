# Contracts: Notifications and Reminders

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This folder points to them and adds the interfaces that exist only
for this slice.

## Canonical files changed by this slice

| File | What changes | When | Verified by |
|---|---|---|---|
| [`contracts/events/reminder-due.schema.json`](../../../contracts/events/reminder-due.schema.json) | New. `data.scheduledAt`, source `teampulse.scheduler` (research R10) | Phase 1 (done) | The worker's reader contract test (research R4), the dispatcher's schedule tests, the `notifications` smoke check |
| [`contracts/events/schedules.json`](../../../contracts/events/schedules.json), [`schedules.schema.json`](../../../contracts/events/schedules.schema.json) | New. The `reminder-due-daily` schedule (research R10, D28) | Phase 1 (done) | The dispatcher's schedule tests; the CDK in slice 9 |
| [`contracts/notifications/notification-entry.schema.json`](../../../contracts/notifications/notification-entry.schema.json) | New. The notification entry, one branch per kind (data model section 8) | Phase 1 (done) | The worker's entry tests (every entry the tests produce), the `notifications` smoke check |
| [`contracts/events/routing.json`](../../../contracts/events/routing.json) | Eight rules targeting the `notification` queue (data model section 12) | With the task that teaches the dispatcher to forward to queues (research R11) | The dispatcher's routing and startup tests, the `notifications` smoke check |

**Unchanged:** `envelope.schema.json`, `routing.schema.json` (it already allows the `sqs`
target), and the eight schemas the worker consumes. The worker's readers are checked against
each of them (research R4).

The Notification service has **no OpenAPI document**: it has no public operations (FR-006).
Its only endpoint is `/health`, which the existing `WorkerConformanceTests` cover.

## Events at a glance (after this slice)

| `detail-type` | `source` | Routed to |
|---|---|---|
| `HabitCreated`, `HabitArchived` | `teampulse.habit` | `notification` queue |
| `HabitCompleted` | `teampulse.habit` | `challenge-processor`, `notification` queue |
| `ActivityLogged` | `teampulse.tracking` | `streak-processor`, `challenge-processor`, `notification` queue |
| `StreakUpdated` | `teampulse.tracking` | `challenge-processor`, `notification` queue |
| `ChallengeJoined` | `teampulse.challenge` | `challenge-processor`, `notification` queue |
| `ChallengeProgressUpdated`, `BadgeAwarded` | `teampulse.challenge` | `notification` queue |
| `ReminderDue` | `teampulse.scheduler` | Not on the bus: the `reminder-due-daily` schedule writes it to the `notification` queue |

Slice 7 adds its `analytics-aggregator` rules beside these.

## Interfaces specific to this slice

- [queue-delivery.md](queue-delivery.md): how the local dispatcher forwards to queues, fires the
  schedule, runs it on demand, and lists the notification dead-letter queue.
- [notification-delivery.md](notification-delivery.md): how the worker handles a queue message,
  what it dead-letters, and where and how notification entries are written and read.
