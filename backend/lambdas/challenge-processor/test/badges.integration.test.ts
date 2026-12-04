// Badges against DynamoDB Local (tasks T067; data-model.md sections 8, 11 and 14, FR-022, FR-023).
import assert from 'node:assert/strict';
import { after, before, describe, it } from 'node:test';
import {
  Processor,
  activityLogged,
  createProgressTable,
  day,
  eventIdOf,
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

describe('awarding', () => {
  it('first-step on the first done day, not on a missed one; awardedOn is the logged day', async () => {
    const member = newMember();
    await processor.log(member, { date: day(-2), status: 'missed' });
    assert.deepEqual(await processor.badgeIds(member), []);

    const event = await processor.log(member, { date: day(-1), status: 'done' });
    const [badge] = await processor.badges(member);
    assert.equal(badge?.pk, `USER#${member.userId}`);
    assert.equal(badge?.sk, 'BADGE#first-step');
    assert.equal(badge?.badgeId, 'first-step');
    assert.equal(badge?.awardedOn, day(-1));
    assert.equal(badge?.eventId, eventIdOf(event));
    assert.match(badge?.awardedAt ?? '', /^\d{4}-\d{2}-\d{2}T/);
  });

  it('a streak jump from 5 to 9 earns one-week-strong and not thirty-day-habit; awardedOn is the occurredAt date', async () => {
    const member = newMember();
    await processor.deliver(streakUpdated(member, 5));
    assert.deepEqual(await processor.badgeIds(member), []);
    const occurredAt = '2026-12-01T23:30:00.000Z';
    await processor.deliver(streakUpdated(member, 9, { occurredAt }));
    const badges = await processor.badges(member);
    assert.deepEqual(badges.map((b) => b.badgeId), ['one-week-strong']);
    assert.equal(badges[0]?.awardedOn, '2026-12-01');
  });

  it('goal-achieved on HabitCompleted', async () => {
    const member = newMember();
    await processor.deliver(habitCompleted(member));
    assert.deepEqual(await processor.badgeIds(member), ['goal-achieved']);
  });

  it('challenge-finisher when a progress item reaches its target, dated reachedTargetOn', async () => {
    const member = newMember();
    const challenge = newChallenge({ target: 2 });
    await processor.join(member, challenge, day(-3));
    await processor.log(member, { date: day(-1), status: 'done' });
    assert.ok(!(await processor.badgeIds(member)).includes('challenge-finisher'));

    await processor.log(member, { date: day(-3), status: 'done' });
    const progress = await processor.progress(member, challenge);
    assert.equal(progress?.reachedTargetOn, day(-1));
    const finisher = (await processor.badges(member)).find((b) => b.badgeId === 'challenge-finisher');
    assert.equal(finisher?.awardedOn, day(-1));
  });

  it('a join whose already-counted days reach the target awards challenge-finisher', async () => {
    const member = newMember();
    await processor.log(member, { date: day(0), status: 'done' });
    await processor.join(member, newChallenge({ target: 1 }));
    const finisher = (await processor.badges(member)).find((b) => b.badgeId === 'challenge-finisher');
    assert.equal(finisher?.awardedOn, day(0));
  });

  it('each award publishes one BadgeAwarded with userId and badgeId only', async () => {
    const member = newMember();
    await processor.log(member, { date: day(0), status: 'done', correlationId: 'corr-badge' });
    const awards = processor.badgeAwards(member);
    assert.equal(awards.length, 1);
    assert.deepEqual(awards[0]!.data, { userId: member.userId, badgeId: 'first-step' });
    assert.equal(awards[0]!.envelope.correlationId, 'corr-badge');
  });
});

describe('never twice, never withdrawn', () => {
  it('two events awarding the same badge at once award it once', async () => {
    const member = newMember();
    await Promise.all([
      processor.deliver(activityLogged(member, { date: day(0), status: 'done' })),
      processor.deliver(activityLogged(member, { date: day(-1), status: 'done', habitId: crypto.randomUUID() })),
    ]);
    assert.deepEqual(await processor.badgeIds(member), ['first-step']);
    assert.equal(processor.badgeAwards(member).length, 1);
  });

  it('FR-023: a correction that undoes the trigger keeps the badge', async () => {
    const member = newMember();
    const challenge = newChallenge({ target: 1 });
    await processor.join(member, challenge);
    await processor.log(member, { date: day(0), status: 'done' });
    await processor.log(member, { date: day(0), status: 'missed' });
    await processor.deliver(streakUpdated(member, 7));
    await processor.deliver(streakUpdated(member, 1));
    assert.deepEqual(await processor.badgeIds(member), ['challenge-finisher', 'first-step', 'one-week-strong']);
    assert.equal((await processor.progress(member, challenge))?.countedDays, 0);
  });

  it('a stale done change still earns first-step: the member did mark a habit as done', async () => {
    const member = newMember();
    await processor.log(member, { date: day(0), status: 'missed', occurredAt: new Date(Date.now() - 1000).toISOString() });
    await processor.log(member, { date: day(0), status: 'done', occurredAt: new Date(Date.now() - 60_000).toISOString() });
    assert.equal((await processor.days(member))[0]?.status, 'missed');
    assert.deepEqual(await processor.badgeIds(member), ['first-step']);
  });

  it('a StreakUpdated below every threshold, or for held badges, writes nothing', async () => {
    const member = newMember();
    await processor.deliver(streakUpdated(member, 31));
    const items = await processor.allItems();
    const published = processor.bus.entries.length;
    await processor.deliver(streakUpdated(member, 6));
    await processor.deliver(streakUpdated(member, 40));
    assert.deepEqual(await processor.allItems(), items);
    assert.equal(processor.bus.entries.length, published);
  });
});
