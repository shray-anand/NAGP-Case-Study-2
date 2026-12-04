# Contract change: the shared consumer module (`@teampulse/lambda-shared`)

This amends slice 5's [consumer-module.md](../../004-event-pipeline-streaks/contracts/consumer-module.md)
(research R12). Everything not mentioned here is unchanged.

## `ProcessResult.outcome`

`'applied' | 'stale' | 'unchanged'`. `unchanged` means the event was valid and current but there
was nothing to do, for example a `StreakUpdated` below every badge threshold, or a badge the member
already holds.

## `ProcessResult.committed` (added in implementation)

An optional `committed?: () => void`. The module calls it once, after the attempt whose transaction
commits, and never for an empty result or a cancelled attempt. A consumer logs counts of what it
changed there (`standing_updated`, `badge_awarded`), so a conflict retry never logs a change twice
(research R19).

## What the returned handler does (step 3, changed)

3. Call `process`.
   - **New:** if it returns no `writes` and no `publish`, commit nothing. No transaction and no
     processed-event record. Log `event_processed` with the returned `outcome` and `published: 0`,
     and resolve.
   - Otherwise, as before: commit `writes` plus the processed-event record in one
     `TransactWriteItems`, with the conflict handling and retries unchanged.

## Why repeat detection still holds

A consumer's `process` must return an empty result only when the event changes nothing *given the
current state*. Redelivering such an event runs `process` again on the then-current state, and
both consumers' state only moves forward:
- day statuses by `occurredAt` and `eventId`, so an older change stays stale;
- badges once, so an already-held badge stays held;
- progress and standings only through writes that are recorded with their event.

So a redelivery of an empty-result event is again empty, or applies what is now due exactly once.

## Rules for consumers (added)

- Return `{ writes: [], publish: [], outcome: 'stale' | 'unchanged' }` only when nothing changes.
  Never return events without the writes that justify them.

## Tests that change

- The module: "an empty result writes nothing and logs `event_processed`"; "a redelivered
  empty-result event is processed again and is still empty".
- `streak-processor`: its stale-event integration test now expects no processed-event record.
