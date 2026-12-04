// Repeats, concurrency, invalid events and an unreachable store (task T043; FR-016, FR-017, SC-004,
// spec US3 scenarios 2, 5 and 6, data-model.md sections 1, 3 and 4).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import { DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { DynamoDBDocumentClient } from '@aws-sdk/lib-dynamodb';
import {
  Aggregator,
  DEAD_LETTER_QUEUE_URL,
  activityLogged,
  busEvent,
  createTables,
  day,
  habitCompleted,
  newMember,
  startDynamo,
  streakUpdated,
  type Dynamo,
} from './harness.ts';

let dynamo: Dynamo;
let aggregator: Aggregator;

before(async () => {
  dynamo = await startDynamo();
  aggregator = new Aggregator(dynamo, await createTables(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('redelivery', () => {
  it('SC-004: every event delivered a second time changes no item in either table', async () => {
    const teamId = randomUUID();
    const [a, b] = [newMember(teamId), newMember(teamId)];
    const events = [
      activityLogged(a, { date: day(0), status: 'done' }),
      activityLogged(b, { date: day(-1), status: 'done' }),
      activityLogged(a, { date: day(-1), status: 'done' }),
      activityLogged(a, { date: day(0), status: 'missed' }),
      streakUpdated(a, 8),
      habitCompleted(b),
    ];
    for (const event of events) {
      await aggregator.deliver(event);
    }
    const items = await aggregator.allItems();
    const processed = aggregator.logsNamed('event_processed').length;

    for (const event of [...events].reverse()) {
      await aggregator.deliver(event);
    }
    assert.deepEqual(await aggregator.allItems(), items);
    const repeats = aggregator.logsNamed('event_processed').slice(processed);
    assert.equal(repeats.length, events.length);
    assert.ok(repeats.every((l) => l.outcome === 'duplicate'));
  });

  it('concurrent logs of two habits of one member, same type and day, both count', async () => {
    const member = newMember();
    const other = randomUUID();
    await Promise.all([
      aggregator.log(member, { date: day(0), status: 'done' }),
      aggregator.log(member, { date: day(0), status: 'done', habitId: other }),
    ]);
    assert.deepEqual(await aggregator.memberDay(member, day(0)), { done: 2, missed: 0, completed: 0 });
    assert.deepEqual(await aggregator.bucket(member.teamId, day(0)), { done: 2, missed: 0, contributors: [member.userId] });
  });

  it('two concurrent changes of the same habit on different days both apply', async () => {
    const member = newMember();
    const retries = aggregator.logsNamed('consumer_conflict_retry').length;
    await Promise.all([1, 2, 3].map((n) => aggregator.log(member, { date: day(-n), status: 'done' })));
    const runs = await aggregator.runs(member);
    assert.deepEqual(runs?.runs, [`${day(-3)}/${day(-1)}`]);
    assert.equal(runs?.version, 3);
    for (const n of [1, 2, 3]) {
      assert.deepEqual(await aggregator.memberDay(member, day(-n)), { done: 1, missed: 0, completed: 0 });
    }
    // At least one lost the race on the version condition and processed again.
    assert.ok(aggregator.logsNamed('consumer_conflict_retry').length > retries);
  });
});

describe('dead-lettering', () => {
  it('an invalid payload is dead-lettered on the first attempt, nothing is written, and the handler resolves', async () => {
    const before = await aggregator.allItems();
    const messages = aggregator.sqs.messages.length;
    const member = newMember();
    const event = activityLogged(member, { date: day(0), status: 'done' });
    ((event.detail as { data: Record<string, unknown> }).data).status = 'skipped';
    await aggregator.handler(event);
    assert.equal(aggregator.sqs.messages.length, messages + 1);
    assert.equal(aggregator.sqs.messages.at(-1)?.QueueUrl, DEAD_LETTER_QUEUE_URL);
    assert.deepEqual(await aggregator.allItems(), before);
    assert.equal(aggregator.logsNamed('event_rejected').at(-1)?.eventId, (event.detail as { eventId: string }).eventId);
  });

  it('an event of a kind it does not accept is dead-lettered too', async () => {
    const messages = aggregator.sqs.messages.length;
    await aggregator.handler(busEvent('teampulse.habit', 'HabitCreated', { habitId: randomUUID() }));
    assert.equal(aggregator.sqs.messages.length, messages + 1);
  });

  it('with the tables unreachable the handler rejects and writes no processed record, so the platform retries', async () => {
    const unreachable = new DynamoDBClient({
      region: 'us-east-1',
      endpoint: 'http://127.0.0.1:9',
      credentials: { accessKeyId: 'local', secretAccessKey: 'local' },
      maxAttempts: 1,
    });
    const broken = new Aggregator(dynamo, aggregator.tables, { db: DynamoDBDocumentClient.from(unreachable) });
    const event = activityLogged(newMember(), { date: day(0), status: 'done' });
    await assert.rejects(broken.handler(event));
    assert.equal(await aggregator.processedRecord((event.detail as { eventId: string }).eventId), undefined);
    unreachable.destroy();
  });
});
