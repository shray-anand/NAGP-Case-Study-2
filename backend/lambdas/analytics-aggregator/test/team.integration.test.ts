// analytics-aggregator's team buckets against DynamoDB Local (task T029; data-model.md sections 5
// and 7, FR-008, FR-013).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import { TransactWriteCommand } from '@aws-sdk/lib-dynamodb';
import {
  Aggregator,
  activityLogged,
  createTables,
  day,
  habitCompleted,
  newMember,
  occurredAtOf,
  startDynamo,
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

describe('team buckets', () => {
  it('an ActivityLogged adds its deltas and its member, with every bucket attribute', async () => {
    const member = newMember();
    await aggregator.log(member, { date: day(-1), status: 'done' });
    const item = await aggregator.bucketItem(member.teamId, day(-1));
    assert.ok(item);
    assert.equal(item.teamId, member.teamId);
    assert.equal(item.date, day(-1));
    assert.equal(item.activityType, 'exercise');
    assert.equal(item.done, 1);
    assert.equal(item.missed, 0);
    assert.deepEqual([...(item.contributors as Set<string>)], [member.userId]);
    assert.equal(item.expiresAt, dateExpiresAt(day(-1)));
  });

  it('a correction moves the counts and keeps the contributor', async () => {
    const member = newMember();
    await aggregator.log(member, { date: day(-1), status: 'done' });
    await aggregator.log(member, { date: day(-1), status: 'missed' });
    assert.deepEqual(await aggregator.bucket(member.teamId, day(-1)), { done: 0, missed: 1, contributors: [member.userId] });
  });

  it('members of one team logging the same type and day at once all count', async () => {
    const teamId = randomUUID();
    const members = Array.from({ length: 4 }, () => newMember(teamId));
    await Promise.all(members.map((m) => aggregator.log(m, { date: day(0), status: 'done' })));
    const bucket = await aggregator.bucket(teamId, day(0));
    assert.equal(bucket?.done, 4);
    assert.deepEqual(bucket?.contributors, members.map((m) => m.userId).sort());
  });

  it('a stale change and a HabitCompleted leave the team table unchanged', async () => {
    const member = newMember();
    const first = await aggregator.log(member, { date: day(0), status: 'done' });
    const before = (await aggregator.allItems()).team;
    await aggregator.log(member, {
      date: day(0),
      status: 'missed',
      occurredAt: new Date(Date.parse(occurredAtOf(first)) - 60_000).toISOString(),
    });
    await aggregator.deliver(habitCompleted(member));
    assert.deepEqual((await aggregator.allItems()).team, before);
  });

  it("FR-013: the manager's own day counts in the team's bucket like any member's", async () => {
    const teamId = randomUUID();
    const manager = newMember(teamId);
    const employee = newMember(teamId);
    await aggregator.log(manager, { date: day(0), status: 'done', activityType: 'sleep' });
    await aggregator.log(employee, { date: day(0), status: 'missed', activityType: 'sleep' });
    assert.deepEqual(await aggregator.bucket(teamId, day(0), 'sleep'), {
      done: 1,
      missed: 1,
      contributors: [manager.userId, employee.userId].sort(),
    });
  });

  it('one failing condition leaves both tables unchanged, and the transaction holds at most 5 items', async () => {
    const member = newMember();
    await aggregator.log(member, { date: day(0), status: 'done' });
    const before = await aggregator.allItems();

    // Make the next attempt see a stale version: every attempt's runs condition fails.
    const sizes: number[] = [];
    const db = dynamo.db;
    const failing = new Aggregator(dynamo, aggregator.tables, {
      db: {
        send: async (command: { input: { TransactItems?: unknown[] } }) => {
          if (command instanceof TransactWriteCommand) {
            sizes.push(command.input.TransactItems?.length ?? 0);
            const items = command.input.TransactItems as Array<{ Put?: { ExpressionAttributeValues?: Record<string, unknown> } }>;
            const runsPut = items[0]?.Put;
            if (runsPut?.ExpressionAttributeValues) {
              runsPut.ExpressionAttributeValues[':version'] = -1;
            }
          }
          return db.send(command as never);
        },
      } as never,
      conflictDelay: async () => undefined,
    });
    await assert.rejects(failing.handler(activityLogged(member, { date: day(0), status: 'missed' })), { name: 'TransactionCanceledException' });
    assert.deepEqual(await aggregator.allItems(), before);
    assert.ok(sizes.length > 0 && sizes.every((n) => n <= 5), `transaction sizes ${sizes.join(', ')}`);
    assert.ok(sizes.includes(5));
  });
});
