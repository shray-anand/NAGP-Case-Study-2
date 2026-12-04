// analytics-aggregator's member side against DynamoDB Local (task T015; data-model.md sections 1 to
// 4, 7 and 12, research R4).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import {
  Aggregator,
  createTables,
  day,
  eventIdOf,
  habitCompleted,
  newMember,
  occurredAtOf,
  startDynamo,
  streakUpdated,
  writeExpiryRange,
  type Dynamo,
} from './harness.ts';
import { dateExpiresAt } from '../src/projection.ts';

let dynamo: Dynamo;
let aggregator: Aggregator;

before(async () => {
  dynamo = await startDynamo();
  aggregator = new Aggregator(dynamo, await createTables(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

const older = (event: Record<string, unknown>): string => new Date(Date.parse(occurredAtOf(event)) - 60_000).toISOString();

describe('ActivityLogged', () => {
  it('done: the runs item, the day status and the member day', async () => {
    const member = newMember();
    const started = Date.now();
    const event = await aggregator.log(member, { date: day(-1), status: 'done' });

    const runs = await aggregator.runs(member);
    assert.ok(runs);
    assert.equal(runs.habitId, member.habitId);
    assert.equal(runs.activityType, 'exercise');
    assert.deepEqual(runs.runs, [`${day(-1)}/${day(-1)}`]);
    assert.equal(runs.version, 1);
    assert.ok(Date.parse(runs.updatedAt) >= started - 1000);
    const [low, high] = writeExpiryRange(started);
    assert.ok(runs.expiresAt >= low && runs.expiresAt <= high);

    const status = await aggregator.status(member, day(-1));
    assert.equal(status?.status, 'done');
    assert.equal(status?.changedAt, occurredAtOf(event));
    assert.equal(status?.eventId, eventIdOf(event));
    assert.equal(status?.expiresAt, dateExpiresAt(day(-1)));

    const memberDay = await aggregator.memberDayItem(member, day(-1));
    assert.equal(memberDay?.done, 1);
    assert.equal(memberDay?.missed, 0);
    assert.equal(memberDay?.date, day(-1));
    assert.equal(memberDay?.activityType, 'exercise');
    assert.equal(memberDay?.expiresAt, dateExpiresAt(day(-1)));
    assert.equal(aggregator.outcomeOf(event), 'applied');
    assert.ok(await aggregator.processedRecord(eventIdOf(event)));
  });

  it('a correction to missed moves the counts and removes the run', async () => {
    const member = newMember();
    await aggregator.log(member, { date: day(-1), status: 'done' });
    await aggregator.log(member, { date: day(-1), status: 'missed' });
    assert.deepEqual(await aggregator.memberDay(member, day(-1)), { done: 0, missed: 1, completed: 0 });
    const runs = await aggregator.runs(member);
    assert.deepEqual(runs?.runs, []);
    assert.equal(runs?.version, 2);
  });

  it('a newer change with the same status rewrites the day status with zero deltas', async () => {
    const member = newMember();
    await aggregator.log(member, { date: day(0), status: 'done' });
    const second = await aggregator.log(member, { date: day(0), status: 'done' });
    assert.equal((await aggregator.status(member, day(0)))?.eventId, eventIdOf(second));
    assert.deepEqual(await aggregator.memberDay(member, day(0)), { done: 1, missed: 0, completed: 0 });
    assert.equal((await aggregator.runs(member))?.version, 2);
    assert.equal(aggregator.outcomeOf(second), 'applied');
  });

  it('an older change is stale: nothing is written and no processed record', async () => {
    const member = newMember();
    const first = await aggregator.log(member, { date: day(0), status: 'done' });
    const before = await aggregator.partition(member);
    const stale = await aggregator.log(member, { date: day(0), status: 'missed', occurredAt: older(first) });
    assert.deepEqual(await aggregator.partition(member), before);
    assert.equal(await aggregator.processedRecord(eventIdOf(stale)), undefined);
    assert.equal(aggregator.outcomeOf(stale), 'stale');
  });

  it('two habits of one type on one day add up in one member day', async () => {
    const member = newMember();
    const other = randomUUID();
    await aggregator.log(member, { date: day(-2), status: 'done' });
    await aggregator.log(member, { date: day(-2), status: 'missed', habitId: other });
    assert.deepEqual(await aggregator.memberDay(member, day(-2)), { done: 1, missed: 1, completed: 0 });
  });
});

describe('StreakUpdated', () => {
  it('sets the longest streak, and an older one is stale', async () => {
    const member = newMember();
    await aggregator.log(member, { date: day(0), status: 'done' });
    const update = streakUpdated(member, 7);
    await aggregator.deliver(update);
    const runs = await aggregator.runs(member);
    assert.equal(runs?.longestStreak, 7);
    assert.equal(runs?.streakChangedAt, occurredAtOf(update));
    assert.equal(runs?.streakEventId, eventIdOf(update));
    assert.equal(runs?.version, 2);
    assert.equal(runs?.activityType, 'exercise');

    const stale = streakUpdated(member, 2, { occurredAt: older(update) });
    await aggregator.deliver(stale);
    assert.equal((await aggregator.runs(member))?.longestStreak, 7);
    assert.equal(aggregator.outcomeOf(stale), 'stale');
  });

  it('arriving before any ActivityLogged creates the runs item without a type; a later log fills it in', async () => {
    const member = newMember();
    await aggregator.deliver(streakUpdated(member, 3));
    const first = await aggregator.runs(member);
    assert.equal(first?.activityType, undefined);
    assert.deepEqual(first?.runs, []);
    assert.equal(first?.longestStreak, 3);
    assert.equal(first?.version, 1);

    await aggregator.log(member, { date: day(0), status: 'done', activityType: 'sleep' });
    const filled = await aggregator.runs(member);
    assert.equal(filled?.activityType, 'sleep');
    assert.equal(filled?.longestStreak, 3);
    assert.deepEqual(filled?.runs, [`${day(0)}/${day(0)}`]);
  });
});

describe('HabitCompleted', () => {
  it('sets completedOn and counts one completion; a second one is unchanged', async () => {
    const member = newMember();
    const event = habitCompleted(member, { activityType: 'hydration' });
    await aggregator.deliver(event);
    const date = occurredAtOf(event).slice(0, 10);
    const runs = await aggregator.runs(member);
    assert.equal(runs?.completedOn, date);
    assert.equal(runs?.activityType, 'hydration');
    assert.deepEqual(await aggregator.memberDay(member, date, 'hydration'), { done: 0, missed: 0, completed: 1 });

    const again = habitCompleted(member, { activityType: 'hydration' });
    await aggregator.deliver(again);
    assert.deepEqual(await aggregator.memberDay(member, date, 'hydration'), { done: 0, missed: 0, completed: 1 });
    assert.equal(aggregator.outcomeOf(again), 'unchanged');
    assert.equal(await aggregator.processedRecord(eventIdOf(again)), undefined);
  });
});

describe('publishing and logging', () => {
  it('publishes nothing, and event_processed carries the outcome and IDs only', async () => {
    const member = newMember();
    const published = aggregator.bus.entries.length;
    const event = await aggregator.log(member, { date: day(-3), status: 'missed', activityType: 'mindfulness' });
    assert.equal(aggregator.bus.entries.length, published);
    const [entry] = aggregator.logsFor(event).filter((l) => l.eventName === 'event_processed');
    assert.ok(entry);
    assert.equal(entry.outcome, 'applied');
    const text = JSON.stringify(aggregator.logsFor(event));
    for (const forbidden of ['mindfulness', 'missed', day(-3)]) {
      assert.ok(!text.includes(`"${forbidden}"`) && !text.includes(forbidden), `the log holds ${forbidden}`);
    }
  });
});
