// Repeats, a crash before publishing, concurrency and expiry (tasks T043; SC-003, US2-4, US2-7).
import assert from 'node:assert/strict';
import { after, before, describe, it } from 'node:test';
import { PROCESSED_EVENT_TTL_DAYS } from '@teampulse/lambda-shared';
import { Processor, activityLogged, createStreakTable, newMember, startDynamo, values, type Dynamo } from './harness.ts';

let dynamo: Dynamo;
let processor: Processor;

before(async () => {
  dynamo = await startDynamo();
  processor = new Processor(dynamo, await createStreakTable(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('redelivery', () => {
  it('SC-003: delivering every event a second time changes no streak and publishes nothing more', async () => {
    const member = newMember();
    const events = [];
    for (const [date, status] of [['2026-11-26', 'done'], ['2026-11-27', 'done'], ['2026-11-28', 'missed'], ['2026-11-29', 'done'], ['2026-11-27', 'missed']] as const) {
      events.push(await processor.log(member, { date, status }));
    }
    const streak = await processor.streak(member);
    const days = await processor.days(member);
    const published = processor.bus.entries.length;

    for (const event of [...events].reverse()) {
      await processor.handler(event);
    }

    assert.deepEqual(await processor.streak(member), streak);
    assert.deepEqual(await processor.days(member), days);
    assert.equal(processor.bus.entries.length, published);
    assert.equal(processor.logsNamed('event_processed').filter((l) => l.outcome === 'duplicate').length, events.length);
  });

  it('US2-7: a crash before the bus accepts StreakUpdated → the next delivery republishes it with the same eventId', async () => {
    const member = newMember();
    const event = activityLogged(member, { date: '2026-11-30', status: 'done' });
    processor.bus.failNext = 1;
    await assert.rejects(processor.handler(event));
    const streak = await processor.streak(member);
    assert.deepEqual(values(streak), { currentStreak: 1, longestStreak: 1 });
    const eventId = (event.detail as { eventId: string }).eventId;
    const record = await processor.processedRecord(eventId);
    assert.equal(record?.sentAt, undefined);
    const stored = JSON.parse((record?.outgoing as Array<{ detail: string }>)[0]!.detail) as { eventId: string };

    await processor.handler(event);

    const published = processor.published(member);
    assert.equal(published.length, 1);
    assert.equal(published[0]!.envelope.eventId, stored.eventId);
    assert.deepEqual(await processor.streak(member), streak);
    assert.ok((await processor.processedRecord(eventId))?.sentAt);
  });

  it('concurrent deliveries for one habit end at the right streak', async () => {
    const member = newMember();
    const dates = Array.from({ length: 20 }, (_, i) => `2026-11-${String(i + 1).padStart(2, '0')}`);
    // Twenty writers on one Streak item can exhaust a delivery's 3 in-handler attempts; the
    // handler then rejects and the platform redelivers (research R5). Redeliver the same event
    // the way the platform does, until it succeeds.
    const deliverWithPlatformRetries = async (event: Record<string, unknown>) => {
      for (let attempt = 1; ; attempt++) {
        try {
          await processor.handler(event);
          return;
        } catch (error) {
          if (attempt >= 10 || !(error instanceof Error) || error.name !== 'TransactionCanceledException') {
            throw error;
          }
          await new Promise((resolve) => setTimeout(resolve, 20 * attempt));
        }
      }
    };
    await Promise.all(dates.map((date) => deliverWithPlatformRetries(activityLogged(member, { date, status: 'done' }))));

    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 20, longestStreak: 20 });
    assert.equal((await processor.days(member)).length, 20);
    assert.ok(processor.logsNamed('consumer_conflict_retry').length > 0, 'expected at least one conflict retry');
  });

  it('every processed-event record expires 7 days after it was processed', async () => {
    const member = newMember();
    const event = await processor.log(member, { date: '2026-11-30', status: 'done' });
    const record = await processor.processedRecord((event.detail as { eventId: string }).eventId);
    assert.ok(record);
    const processedAt = Date.parse(record.processedAt as string) / 1000;
    assert.equal(record.expiresAt, Math.floor(processedAt) + PROCESSED_EVENT_TTL_DAYS * 86400);
  });
});
