// Repeats, a crash before publishing, concurrency and the transaction size (tasks T046, T068;
// SC-004, FR-010, research R6 and R14).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import {
  Processor,
  activityLogged,
  challengeJoined,
  counted,
  createProgressTable,
  day,
  eventIdOf,
  figures,
  habitCompleted,
  newChallenge,
  newMember,
  startDynamo,
  streakUpdated,
  type Dynamo,
} from './harness.ts';

let dynamo: Dynamo;
let processor: Processor;

before(async () => {
  dynamo = await startDynamo();
  processor = new Processor(dynamo, await createProgressTable(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('redelivery', () => {
  it('SC-004: every event delivered a second time changes no item and publishes nothing more', async () => {
    const teamId = randomUUID();
    const [a, b] = [newMember(teamId), newMember(teamId)];
    const challenge = newChallenge({ target: 2 });
    const events = [
      activityLogged(a, { date: day(0), status: 'done' }),
      challengeJoined(a, challenge, day(-1)),
      challengeJoined(b, challenge, day(-1)),
      activityLogged(b, { date: day(-1), status: 'done' }),
      activityLogged(a, { date: day(-1), status: 'done' }),
      activityLogged(a, { date: day(0), status: 'missed' }),
      // Stale: older than the stored status of that day.
      activityLogged(a, { date: day(0), status: 'done', occurredAt: new Date(Date.now() - 24 * 3600 * 1000).toISOString() }),
      streakUpdated(a, 8),
      streakUpdated(a, 3),
      habitCompleted(b),
    ];
    for (const event of events) {
      await processor.deliver(event);
    }
    const items = await processor.allItems();
    const published = processor.bus.entries.length;

    for (const event of [...events].reverse()) {
      await processor.deliver(event);
    }

    assert.deepEqual(await processor.allItems(), items);
    assert.equal(processor.bus.entries.length, published);
    assert.deepEqual(await processor.badgeIds(a), ['challenge-finisher', 'first-step', 'one-week-strong']);
    assert.deepEqual(await processor.badgeIds(b), ['first-step', 'goal-achieved']);
  });

  it('a crash before the bus accepts the events: the next delivery republishes them with the same eventIds, and no item changes', async () => {
    const member = newMember();
    const challenge = newChallenge({ target: 1 });
    await processor.join(member, challenge);
    const event = activityLogged(member, { date: day(0), status: 'done' });
    processor.bus.failNext = 1;
    await assert.rejects(processor.handler(event));
    const items = await processor.allItems();
    const record = await processor.processedRecord(eventIdOf(event));
    assert.equal(record?.sentAt, undefined);
    const stored = (record?.outgoing as Array<{ detailType: string; detail: string }>).map((o) => ({
      detailType: o.detailType,
      eventId: (JSON.parse(o.detail) as { eventId: string }).eventId,
    }));
    assert.deepEqual(stored.map((s) => s.detailType).sort(), ['BadgeAwarded', 'BadgeAwarded', 'ChallengeProgressUpdated']);
    const before = processor.bus.entries.length;

    await processor.handler(event);

    const republished = processor.bus.entries.slice(before).map((e) => (JSON.parse(e.Detail) as { eventId: string }).eventId);
    assert.deepEqual(republished.sort(), stored.map((s) => s.eventId).sort());
    const after = await processor.allItems();
    assert.deepEqual(
      after.filter((i) => !String(i.pk).startsWith('PROCESSED#')),
      items.filter((i) => !String(i.pk).startsWith('PROCESSED#')),
    );
    assert.ok((await processor.processedRecord(eventIdOf(event)))?.sentAt);
  });
});

describe('concurrency', () => {
  it('three members of one team logging at once: the standing is exact, after conflict retries', async () => {
    const teamId = randomUUID();
    const members = [newMember(teamId), newMember(teamId), newMember(teamId)];
    const challenge = newChallenge({ target: 2 });
    for (const m of members) {
      await processor.join(m, challenge, day(-3));
    }
    const retries = processor.logsNamed('consumer_conflict_retry').length;

    for (let round = 0; round < 3; round++) {
      await Promise.all(members.map((m) => processor.log(m, { date: day(-round), status: 'done' })));
    }

    assert.deepEqual(figures(await processor.standing(challenge, teamId)), { participants: 3, score: 9, cappedDays: 6, percentComplete: 100 });
    assert.ok(processor.logsNamed('consumer_conflict_retry').length > retries, 'no conflict was retried');
    const last = processor.progressUpdates(challenge).at(-1);
    assert.deepEqual(last?.data, { challengeId: challenge.challengeId, teamId, score: 9, percentComplete: 100, participants: 3 });
  });

  it('a member\'s join and log at the same instant never lose the day (the member lock)', async () => {
    for (let run = 0; run < 25; run++) {
      const member = newMember();
      const challenge = newChallenge({ target: 3 });
      await Promise.all([
        processor.deliver(challengeJoined(member, challenge)),
        processor.deliver(activityLogged(member, { date: day(0), status: 'done' })),
      ]);
      assert.deepEqual(counted(await processor.progress(member, challenge)), [day(0)], `run ${run}`);
      assert.deepEqual(figures(await processor.standing(challenge, member.teamId)), { participants: 1, score: 1, cappedDays: 1, percentComplete: 33 });
    }
  });

  it('two events awarding the same badge at once award it once', async () => {
    const member = newMember();
    await Promise.all([processor.deliver(habitCompleted(member)), processor.deliver(habitCompleted(member))]);
    assert.deepEqual(await processor.badgeIds(member), ['goal-achieved']);
    assert.equal(processor.badgeAwards(member).length, 1);
  });
});

describe('transaction size (research R6)', () => {
  // An ActivityLogged writes the lock, the day, two items per matching challenge, up to two badges
  // and the processed record: 2n + 5 items at worst. The worst case is a new member's first done
  // day in n overlapping challenges of one type, all with target 1, awarding first-step and
  // challenge-finisher. TransactWriteItems takes at most 100 items.
  async function memberInChallenges(n: number) {
    const member = newMember();
    const challenges = Array.from({ length: n }, () => newChallenge({ target: 1 }));
    for (const challenge of challenges) {
      await processor.join(member, challenge);
    }
    return { member, challenges };
  }

  it('47 overlapping challenges (99 items) commit', async () => {
    const { member, challenges } = await memberInChallenges(47);
    await processor.log(member, { date: day(0), status: 'done' });
    for (const challenge of challenges) {
      assert.equal((await processor.progress(member, challenge))?.countedDays, 1);
    }
    assert.deepEqual(await processor.badgeIds(member), ['challenge-finisher', 'first-step']);
  });

  it('48 overlapping challenges (101 items) reject, so the event is retried and then dead-lettered', async () => {
    const { member } = await memberInChallenges(48);
    await assert.rejects(processor.handler(activityLogged(member, { date: day(0), status: 'done' })), (error: Error) => {
      assert.equal(error.name, 'ValidationException');
      assert.match(error.message, /100/);
      return true;
    });
    assert.deepEqual(await processor.badgeIds(member), []);
  });
});
