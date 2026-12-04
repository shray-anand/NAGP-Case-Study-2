// Corrections, late logging and out-of-order changes (tasks T042; US2, FR-014, FR-017).
import assert from 'node:assert/strict';
import { after, before, describe, it } from 'node:test';
import { Processor, createStreakTable, newMember, nextOccurredAt, startDynamo, values, type Dynamo } from './harness.ts';

let dynamo: Dynamo;
let processor: Processor;

before(async () => {
  dynamo = await startDynamo();
  processor = new Processor(dynamo, await createStreakTable(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('US2', () => {
  it('US2-1: a gap day logged late joins the run', async () => {
    const member = newMember();
    await processor.log(member, { date: '2026-11-27', status: 'done' });
    await processor.log(member, { date: '2026-11-29', status: 'done' });
    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 1, longestStreak: 1 });
    await processor.log(member, { date: '2026-11-28', status: 'done' });
    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 3, longestStreak: 3 });
  });

  it('US2-2: a done day inside a run changed to missed splits it, and the longest streak drops', async () => {
    const member = newMember();
    for (const date of ['2026-11-26', '2026-11-27', '2026-11-28', '2026-11-29']) {
      await processor.log(member, { date, status: 'done' });
    }
    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 4, longestStreak: 4 });
    await processor.log(member, { date: '2026-11-28', status: 'missed', previousStatus: 'done' });
    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 1, longestStreak: 2 });
  });

  it('US2-3: missed → done → missed ends at the final status, in every delivery order', async () => {
    const changes = [
      { status: 'missed' as const, occurredAt: nextOccurredAt() },
      { status: 'done' as const, occurredAt: nextOccurredAt() },
      { status: 'missed' as const, occurredAt: nextOccurredAt() },
    ];
    const orders = [[0, 1, 2], [0, 2, 1], [1, 0, 2], [1, 2, 0], [2, 0, 1], [2, 1, 0]];
    for (const order of orders) {
      const member = newMember();
      await processor.log(member, { date: '2026-11-29', status: 'done', occurredAt: '2026-11-29T07:00:00.000Z' });
      for (const index of order) {
        const change = changes[index]!;
        await processor.log(member, { date: '2026-11-30', ...change });
      }
      const days = await processor.days(member);
      assert.equal(days.find((d) => d.sk.endsWith('2026-11-30'))?.status, 'missed', `order ${order.join('')}`);
      assert.deepEqual(values(await processor.streak(member)), { currentStreak: 0, longestStreak: 1 }, `order ${order.join('')}`);
    }
  });

  it('US2-5: a stale change writes nothing, not even a processed-event record, and publishes nothing', async () => {
    const member = newMember();
    await processor.log(member, { date: '2026-11-30', status: 'done', occurredAt: '2026-11-30T09:00:00.000Z' });
    const before = await processor.streak(member);
    const published = processor.published(member).length;

    const stale = await processor.log(member, { date: '2026-11-30', status: 'missed', occurredAt: '2026-11-30T08:00:00.000Z' });

    assert.deepEqual(await processor.streak(member), before);
    assert.equal(processor.published(member).length, published);
    // An empty result commits nothing (specs/005-challenges-leaderboards-badges research R12).
    const record = await processor.processedRecord((stale.detail as { eventId: string }).eventId);
    assert.equal(record, undefined);
    const processed = processor.logsNamed('event_processed').filter((l) => l.eventId === (stale.detail as { eventId: string }).eventId);
    assert.deepEqual(processed.map((l) => l.outcome), ['stale']);
  });

  it('US2-5: a change that leaves both values as they were publishes nothing', async () => {
    const member = newMember();
    await processor.log(member, { date: '2026-11-28', status: 'missed' });
    await processor.log(member, { date: '2026-11-29', status: 'missed' });
    assert.equal(processor.published(member).length, 0);
    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 0, longestStreak: 0 });
  });

  it('US2-6: a change that alters a value publishes exactly one StreakUpdated', async () => {
    const member = newMember();
    await processor.log(member, { date: '2026-11-30', status: 'done' });
    assert.equal(processor.published(member).length, 1);
    await processor.log(member, { date: '2026-11-29', status: 'done' });
    assert.equal(processor.published(member).length, 2);
  });

  it('equal occurredAt: the greater eventId wins', async () => {
    const member = newMember();
    const at = '2026-11-30T09:30:00.000Z';
    await processor.log(member, { date: '2026-11-30', status: 'done', occurredAt: at, eventId: 'ffffffff-0000-4000-8000-000000000000' });
    await processor.log(member, { date: '2026-11-30', status: 'missed', occurredAt: at, eventId: '00000000-0000-4000-8000-000000000000' });
    assert.equal((await processor.days(member))[0]?.status, 'done');
    await processor.log(member, { date: '2026-11-29', status: 'done', occurredAt: at, eventId: '00000000-0000-4000-8000-000000000001' });
    await processor.log(member, { date: '2026-11-29', status: 'missed', occurredAt: at, eventId: 'ffffffff-0000-4000-8000-000000000001' });
    assert.equal((await processor.days(member)).find((d) => d.sk.endsWith('2026-11-29'))?.status, 'missed');
  });
});
