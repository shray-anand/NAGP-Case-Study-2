// The streak processor on DynamoDB Local (tasks T020 and T049; US1, FR-004, FR-017, FR-027).
import assert from 'node:assert/strict';
import { after, before, describe, it } from 'node:test';
import { validateEvent } from '@teampulse/lambda-shared';
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import { createStreakProcessor } from '../src/handler.ts';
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

describe('a member logs three consecutive done days, then misses the next (US1)', () => {
  const member = newMember();

  it('keeps one Streak item with every attribute, one DayStatus item per day, and publishes each change', async () => {
    const correlationIds = ['c-1', 'c-2', 'c-3'];
    const dates = ['2026-11-27', '2026-11-28', '2026-11-29'];
    for (const [i, date] of dates.entries()) {
      await processor.log(member, { date, status: 'done', correlationId: correlationIds[i] });
    }

    const streak = await processor.streak(member);
    assert.ok(streak);
    assert.equal(streak.pk, `USER#${member.userId}`);
    assert.equal(streak.sk, `STREAK#${member.habitId}`);
    assert.equal(streak.userId, member.userId);
    assert.equal(streak.teamId, member.teamId);
    assert.equal(streak.habitId, member.habitId);
    assert.equal(streak.currentStreak, 3);
    assert.equal(streak.longestStreak, 3);
    assert.equal(streak.latestDoneDate, '2026-11-29');
    assert.equal(streak.version, 3);
    assert.match(streak.updatedAt, /^\d{4}-\d{2}-\d{2}T/);

    const days = await processor.days(member);
    assert.deepEqual(days.map((d) => d.sk).sort(), dates.map((d) => `DAY#${member.habitId}#${d}`));
    for (const day of days) {
      assert.equal(day.pk, `USER#${member.userId}`);
      assert.equal(day.status, 'done');
      assert.match(day.changedAt, /^\d{4}-\d{2}-\d{2}T/);
      assert.match(day.eventId, /^[0-9a-f-]{36}$/);
    }

    const published = processor.published(member);
    assert.deepEqual(published.map((p) => [p.data.currentStreak, p.data.longestStreak]), [[1, 1], [2, 2], [3, 3]]);
    for (const [i, { envelope }] of published.entries()) {
      assert.deepEqual(validateEvent('teampulse.tracking', 'StreakUpdated', envelope, streakUpdatedSchema), []);
      assert.equal(envelope.correlationId, correlationIds[i]);
      assert.deepEqual(Object.keys(envelope.data as object).sort(), ['currentStreak', 'habitId', 'longestStreak', 'teamId', 'userId']);
    }
    for (const entry of processor.bus.entries) {
      assert.equal(entry.Source, 'teampulse.tracking');
      assert.equal(entry.DetailType, 'StreakUpdated');
    }
  });

  it('the next day missed: current 0, longest 3, and one more StreakUpdated', async () => {
    await processor.log(member, { date: '2026-11-30', status: 'missed' });
    assert.deepEqual(values(await processor.streak(member)), { currentStreak: 0, longestStreak: 3 });
    const last = processor.published(member).at(-1);
    assert.deepEqual([last?.data.currentStreak, last?.data.longestStreak], [0, 3]);
    assert.equal(processor.published(member).length, 4);
  });
});

describe('a first entry that is missed', () => {
  it('creates a Streak item with zeros and publishes nothing', async () => {
    const member = newMember();
    await processor.log(member, { date: '2026-11-30', status: 'missed' });
    const streak = await processor.streak(member);
    assert.deepEqual(values(streak), { currentStreak: 0, longestStreak: 0 });
    assert.equal(streak?.latestDoneDate, undefined);
    assert.equal(processor.published(member).length, 0);
  });
});

describe('events that can never succeed (FR-004, T049)', () => {
  it('invalid data and an unknown schemaVersion are dead-lettered once, without touching the store', async () => {
    const member = newMember();
    const invalid = activityLogged(member, { date: '2026-11-30', status: 'done' });
    (invalid.detail as { data: Record<string, unknown> }).data.activityType = 'walk';
    const unknownVersion = activityLogged(member, { date: '2026-11-30', status: 'done' });
    (unknownVersion.detail as Record<string, unknown>).schemaVersion = 2;

    const before = processor.sqs.messages.length;
    await processor.handler(invalid);
    await processor.handler(unknownVersion);

    const sent = processor.sqs.messages.slice(before);
    assert.equal(sent.length, 2);
    assert.ok(sent.every((m) => m.MessageAttributes.ErrorCode?.StringValue === 'InvalidEvent'));
    assert.equal(await processor.streak(member), undefined);
    assert.equal((await processor.days(member)).length, 0);
  });

  it('a missing table makes the handler reject, so the platform retries', async () => {
    const broken = createStreakProcessor({
      db: dynamo.db,
      events: processor.bus.asClient(),
      sqs: processor.sqs.asClient(),
      settings: { tableName: 'no-such-table', deadLetterQueueUrl: 'http://queue', eventBusName: 'teampulse' },
    });
    await assert.rejects(broken(activityLogged(newMember(), { date: '2026-11-30', status: 'done' })), {
      name: 'ResourceNotFoundException',
    });
  });
});
