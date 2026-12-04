// challenge-processor against DynamoDB Local (tasks T045; data-model.md sections 4 to 7 and 14,
// research R6, FR-008 to FR-011, FR-032, FR-033).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import {
  Processor,
  TRACE_ID,
  activityLogged,
  busEvent,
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
import { dayExpiresAt } from '../src/progress-store.ts';
import { addDays } from '../src/scoring.ts';

let dynamo: Dynamo;
let processor: Processor;

before(async () => {
  dynamo = await startDynamo();
  processor = new Processor(dynamo, await createProgressTable(dynamo.client));
});

after(async () => {
  await dynamo?.stop();
});

describe('a member in no challenge', () => {
  it('logs a missed day: only the member lock and the day status are written, and nothing is published', async () => {
    const member = newMember();
    const published = processor.bus.entries.length;
    const event = await processor.log(member, { date: day(-1), status: 'missed' });

    const items = await processor.partition(member);
    assert.deepEqual(items.map((i) => i.sk).sort(), ['DAY#exercise#' + day(-1) + '#' + member.habitId, 'MEMBER']);
    assert.equal((await processor.lock(member))?.version, 1);
    const [status] = await processor.days(member);
    assert.equal(status?.status, 'missed');
    assert.equal(status?.changedAt, (event.detail as { occurredAt: string }).occurredAt);
    assert.equal(status?.eventId, eventIdOf(event));
    assert.equal(status?.expiresAt, Date.UTC(...ymd(addDays(day(-1), 10))) / 1000);
    assert.equal(status?.expiresAt, dayExpiresAt(day(-1)));
    assert.equal(processor.bus.entries.length, published);
  });

  it('logs a done day: the day, the lock and first-step, with one BadgeAwarded', async () => {
    const member = newMember();
    await processor.log(member, { date: day(0), status: 'done' });
    assert.deepEqual(await processor.badgeIds(member), ['first-step']);
    assert.equal(processor.badgeAwards(member).length, 1);
    assert.equal(processor.progressUpdates().filter((p) => p.data.teamId === member.teamId).length, 0);
  });
});

describe('joining and logging', () => {
  it('Q2: a done day logged before the join, on the join date, counts; every progress and standing attribute is set', async () => {
    const member = newMember();
    const challenge = newChallenge({ target: 4 });
    await processor.log(member, { date: day(0), status: 'done' });
    await processor.join(member, challenge, day(0));

    const progress = await processor.progress(member, challenge);
    assert.ok(progress);
    assert.equal(progress.challengeId, challenge.challengeId);
    assert.equal(progress.teamId, member.teamId);
    assert.equal(progress.activityType, 'exercise');
    assert.equal(progress.startDate, challenge.startDate);
    assert.equal(progress.endDate, challenge.endDate);
    assert.equal(progress.joinedOn, day(0));
    assert.equal(progress.target, 4);
    assert.deepEqual(counted(progress), [day(0)]);
    assert.equal(progress.countedDays, 1);
    assert.equal(progress.percentComplete, 25);
    assert.equal(progress.reachedTargetOn, undefined);
    assert.equal(progress.version, 1);
    assert.match(progress.updatedAt, /^\d{4}-\d{2}-\d{2}T/);

    const standing = await processor.standing(challenge, member.teamId);
    assert.ok(standing);
    assert.equal(standing.challengeId, challenge.challengeId);
    assert.equal(standing.teamId, member.teamId);
    assert.equal(standing.target, 4);
    assert.deepEqual(figures(standing), { participants: 1, score: 1, cappedDays: 1, percentComplete: 25 });
    assert.equal(standing.version, 1);
    assert.match(standing.updatedAt, /^\d{4}-\d{2}-\d{2}T/);
  });

  it('a join with no days yet stores no countedDates set and zeros', async () => {
    const member = newMember();
    const challenge = newChallenge();
    await processor.join(member, challenge);
    const progress = await processor.progress(member, challenge);
    assert.equal(progress?.countedDates, undefined);
    assert.equal(progress?.countedDays, 0);
    assert.equal(progress?.percentComplete, 0);
    assert.deepEqual(figures(await processor.standing(challenge, member.teamId)), { participants: 1, score: 0, cappedDays: 0, percentComplete: 0 });
  });

  it('a log after the join counts; two habits on one day count once; corrections recount', async () => {
    const member = newMember();
    const challenge = newChallenge({ target: 5 });
    const second = randomUUID();
    await processor.join(member, challenge, day(-1));
    await processor.log(member, { date: day(-1), status: 'done' });
    await processor.log(member, { date: day(-1), status: 'done', habitId: second });
    assert.deepEqual(counted(await processor.progress(member, challenge)), [day(-1)]);

    // One of two done habits corrected to missed: still counts.
    await processor.log(member, { date: day(-1), status: 'missed' });
    assert.deepEqual(counted(await processor.progress(member, challenge)), [day(-1)]);
    assert.equal((await processor.standing(challenge, member.teamId))?.score, 1);

    // The only done habit corrected to missed: stops counting.
    await processor.log(member, { date: day(-1), status: 'missed', habitId: second });
    const progress = await processor.progress(member, challenge);
    assert.deepEqual(counted(progress), []);
    assert.equal(progress?.countedDays, 0);
    assert.deepEqual(figures(await processor.standing(challenge, member.teamId)), { participants: 1, score: 0, cappedDays: 0, percentComplete: 0 });
  });

  it('another activity type, a day before joinedOn and a day after endDate don\'t count', async () => {
    const member = newMember();
    const challenge = newChallenge({ startDate: day(-6), endDate: day(-1), target: 3 });
    await processor.join(member, challenge, day(-3));
    await processor.log(member, { date: day(-2), status: 'done', activityType: 'hydration' });
    await processor.log(member, { date: day(-4), status: 'done' });
    await processor.log(member, { date: day(0), status: 'done' });
    assert.deepEqual(counted(await processor.progress(member, challenge)), []);

    // Late logging of a day inside the window, after the end, still counts.
    await processor.log(member, { date: day(-1), status: 'done' });
    assert.deepEqual(counted(await processor.progress(member, challenge)), [day(-1)]);
  });

  it('two overlapping challenges of one type both count one day', async () => {
    const member = newMember();
    const first = newChallenge();
    const second = newChallenge({ startDate: day(-2), endDate: day(2) });
    await processor.join(member, first);
    await processor.join(member, second);
    await processor.log(member, { date: day(0), status: 'done' });
    assert.deepEqual(counted(await processor.progress(member, first)), [day(0)]);
    assert.deepEqual(counted(await processor.progress(member, second)), [day(0)]);
  });

  it('overshooting the target grows score but not cappedDays; reachedTargetOn is set once', async () => {
    const member = newMember();
    const challenge = newChallenge({ target: 2 });
    await processor.join(member, challenge, day(-4));
    await processor.log(member, { date: day(-3), status: 'done' });
    await processor.log(member, { date: day(-1), status: 'done' });
    assert.equal((await processor.progress(member, challenge))?.reachedTargetOn, day(-1));
    await processor.log(member, { date: day(-2), status: 'done' });

    const progress = await processor.progress(member, challenge);
    assert.equal(progress?.countedDays, 3);
    assert.equal(progress?.percentComplete, 100);
    assert.equal(progress?.reachedTargetOn, day(-1));
    assert.deepEqual(figures(await processor.standing(challenge, member.teamId)), { participants: 1, score: 3, cappedDays: 2, percentComplete: 100 });

    // Never cleared, even when the count drops below the target again.
    await processor.log(member, { date: day(-1), status: 'missed' });
    await processor.log(member, { date: day(-2), status: 'missed' });
    assert.equal((await processor.progress(member, challenge))?.reachedTargetOn, day(-1));
  });
});

describe('events', () => {
  it('one ChallengeProgressUpdated per changed standing, from the new standing, under the incoming correlation ID', async () => {
    const members = [newMember(), newMember(), newMember()];
    const teamId = randomUUID();
    for (const m of members) {
      m.teamId = teamId;
    }
    const challenge = newChallenge({ target: 2 });
    for (const m of members) {
      await processor.join(m, challenge);
    }
    const joined = processor.progressUpdates(challenge);
    assert.deepEqual(joined.map((p) => p.data.participants), [1, 2, 3]);

    const event = activityLogged(members[0]!, { date: day(0), status: 'done', correlationId: 'corr-log-1' });
    await processor.deliver(event);
    const updates = processor.progressUpdates(challenge).slice(3);
    assert.equal(updates.length, 1);
    assert.deepEqual(updates[0]!.data, { challengeId: challenge.challengeId, teamId, score: 1, percentComplete: 16, participants: 3 });
    assert.equal(updates[0]!.envelope.correlationId, 'corr-log-1');
    assert.match(String(updates[0]!.envelope.traceparent), new RegExp(`^00-${TRACE_ID}-`));
  });

  it('a second ChallengeJoined for the same challenge changes nothing: outcome unchanged, nothing written or published', async () => {
    const member = newMember();
    const challenge = newChallenge();
    await processor.join(member, challenge);
    const items = await processor.allItems();
    const published = processor.bus.entries.length;

    const again = challengeJoined(member, challenge);
    await processor.deliver(again);

    assert.deepEqual(await processor.allItems(), items);
    assert.equal(processor.bus.entries.length, published);
    assert.equal(await processor.processedRecord(eventIdOf(again)), undefined);
    assert.deepEqual(processor.logsFor(again).filter((l) => l.eventName === 'event_processed').map((l) => l.outcome), ['unchanged']);
  });

  it('a stale change writes nothing and publishes nothing', async () => {
    const member = newMember();
    const challenge = newChallenge();
    await processor.join(member, challenge);
    await processor.log(member, { date: day(0), status: 'done', occurredAt: new Date(Date.now() - 1000).toISOString() });
    const items = await processor.allItems();
    const published = processor.bus.entries.length;

    const stale = activityLogged(member, { date: day(0), status: 'missed', occurredAt: new Date(Date.now() - 5000).toISOString() });
    await processor.deliver(stale);

    assert.deepEqual(await processor.allItems(), items);
    assert.equal(processor.bus.entries.length, published);
    assert.deepEqual(processor.logsFor(stale).filter((l) => l.eventName === 'event_processed').map((l) => l.outcome), ['stale']);
  });

  it('StreakUpdated below every threshold and a repeated HabitCompleted write nothing', async () => {
    const member = newMember();
    await processor.deliver(habitCompleted(member));
    const items = await processor.allItems();
    const published = processor.bus.entries.length;

    const low = streakUpdated(member, 3);
    const repeat = habitCompleted(member);
    await processor.deliver(low);
    await processor.deliver(repeat);

    assert.deepEqual(await processor.allItems(), items);
    assert.equal(processor.bus.entries.length, published);
    for (const event of [low, repeat]) {
      assert.deepEqual(processor.logsFor(event).filter((l) => l.eventName === 'event_processed').map((l) => l.outcome), ['unchanged']);
    }
  });
});

describe('malformed or unknown events', () => {
  it('a ChallengeJoined with invalid data and an ActivityLogged with schemaVersion 2 reach no process: one InvalidEvent dead letter each', async () => {
    const member = newMember();
    const invalid = challengeJoined(member, newChallenge());
    ((invalid.detail as { data: Record<string, unknown> }).data).target = 0;
    const future = activityLogged(member, { date: day(0), status: 'done', schemaVersion: 2 });
    const before = processor.sqs.messages.length;
    const items = await processor.allItems();

    await processor.handler(invalid);
    await processor.handler(future);

    const letters = processor.sqs.messages.slice(before);
    assert.equal(letters.length, 2);
    for (const letter of letters) {
      assert.equal(letter.QueueUrl, 'http://queue/challenge-processor-dlq');
      assert.equal(letter.MessageAttributes.ErrorCode?.StringValue, 'InvalidEvent');
    }
    assert.deepEqual(await processor.allItems(), items);
  });
});

describe('the progress store unavailable', () => {
  it('rejects with the table missing, so the platform retries', async () => {
    const missing = new Processor(dynamo, `no-such-table-${randomUUID().slice(0, 8)}`);
    await assert.rejects(missing.handler(activityLogged(newMember(), { date: day(0), status: 'done' })));
    // The table-bound processor keeps capturing logs for later tests.
    processor = new Processor(dynamo, processor.table);
  });
});

describe('logs', () => {
  it('FR-032: no entry carries event data values, an activity type, a habit ID or a figure', async () => {
    const member = newMember();
    const teammates = [newMember(member.teamId), newMember(member.teamId)];
    const challenge = newChallenge({ activityType: 'mindfulness', target: 1 });
    processor.logs.length = 0;
    for (const m of [member, ...teammates]) {
      await processor.join(m, challenge);
    }
    await processor.log(member, { date: day(0), status: 'done', activityType: 'mindfulness' });
    await processor.deliver(streakUpdated(member, 8));
    await processor.deliver(habitCompleted(member));

    assert.ok(processor.logsNamed('standing_updated').length >= 4);
    assert.deepEqual(processor.logsNamed('badge_awarded').map((l) => l.badgeId).sort(), [
      'challenge-finisher',
      'first-step',
      'goal-achieved',
      'one-week-strong',
    ]);
    for (const entry of processor.logsNamed('standing_updated')) {
      assert.deepEqual(Object.keys(entry).filter((k) => !BASE_FIELDS.has(k)).sort(), ['challengeId', 'eventName', 'teamId']);
    }
    for (const entry of processor.logsNamed('badge_awarded')) {
      assert.deepEqual(Object.keys(entry).filter((k) => !BASE_FIELDS.has(k)).sort(), ['badgeId', 'eventName']);
    }
    const text = JSON.stringify(processor.logs);
    for (const value of [member.userId, member.habitId, 'mindfulness', '"done"', 'percentComplete', 'countedDays', 'longestStreak']) {
      assert.ok(!text.includes(value), `a log entry contains ${value}`);
    }
  });
});

/** The fields every entry carries: the logger's and the shared module's event context. */
const BASE_FIELDS = new Set(['consumer', 'timestamp', 'level', 'service', 'message', 'eventId', 'detailType', 'correlationId', 'traceId', 'spanId']);

function ymd(date: string): [number, number, number] {
  const [y, m, d] = date.split('-').map(Number) as [number, number, number];
  return [y, m - 1, d];
}

// Keep the unused import list honest for the type checker.
void busEvent;
