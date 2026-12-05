// Routing file and envelope schema (data-model.md sections 5 and 6).
import { describe, it } from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, writeFileSync, copyFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { RoutingFileError, loadEnvelopeValidator, loadRouting } from '../src/routing.ts';

const contractsDir = fileURLToPath(new URL('../../../../contracts/events/', import.meta.url));
const shippedRouting = join(contractsDir, 'routing.json');

/** Writes a routing file next to a copy of the real schema, and returns its path. */
function routingFile(content: unknown): string {
  const dir = mkdtempSync(join(tmpdir(), 'routing-'));
  copyFileSync(join(contractsDir, 'routing.schema.json'), join(dir, 'routing.schema.json'));
  const file = join(dir, 'routing.json');
  writeFileSync(file, typeof content === 'string' ? content : JSON.stringify(content));
  return file;
}

const rule = (name: string, source = 'teampulse.tracking', detailType = 'ActivityLogged') => ({
  name,
  source,
  detailType,
  targets: [{ type: 'lambda', function: 'streak-processor' }],
});

describe('routing file', () => {
  it('loads the shipped contracts/events/routing.json', () => {
    const router = loadRouting(shippedRouting);
    const lambda = (fn: string) => [{ type: 'lambda', function: fn }];
    const queue = (name: string) => [{ type: 'sqs', queue: name }];
    // Slice 5's rule unchanged (specs/004-event-pipeline-streaks data-model.md section 6), then the
    // four challenge-processor rules (specs/005-challenges-leaderboards-badges data-model.md section 15),
    // then the three analytics-aggregator rules (specs/006-insights-manager-view data-model.md section 11),
    // then the notification queue's rules (specs/007-notifications-reminders data-model.md section 12).
    assert.deepEqual(router.rules, [
      { name: 'activity-logged-to-streak-processor', source: 'teampulse.tracking', detailType: 'ActivityLogged', targets: lambda('streak-processor') },
      { name: 'challenge-joined-to-challenge-processor', source: 'teampulse.challenge', detailType: 'ChallengeJoined', targets: lambda('challenge-processor') },
      { name: 'activity-logged-to-challenge-processor', source: 'teampulse.tracking', detailType: 'ActivityLogged', targets: lambda('challenge-processor') },
      { name: 'streak-updated-to-challenge-processor', source: 'teampulse.tracking', detailType: 'StreakUpdated', targets: lambda('challenge-processor') },
      { name: 'habit-completed-to-challenge-processor', source: 'teampulse.habit', detailType: 'HabitCompleted', targets: lambda('challenge-processor') },
      { name: 'activity-logged-to-analytics-aggregator', source: 'teampulse.tracking', detailType: 'ActivityLogged', targets: lambda('analytics-aggregator') },
      { name: 'streak-updated-to-analytics-aggregator', source: 'teampulse.tracking', detailType: 'StreakUpdated', targets: lambda('analytics-aggregator') },
      { name: 'habit-completed-to-analytics-aggregator', source: 'teampulse.habit', detailType: 'HabitCompleted', targets: lambda('analytics-aggregator') },
      { name: 'habit-created-to-notification', source: 'teampulse.habit', detailType: 'HabitCreated', targets: queue('notification') },
      { name: 'habit-archived-to-notification', source: 'teampulse.habit', detailType: 'HabitArchived', targets: queue('notification') },
      { name: 'habit-completed-to-notification', source: 'teampulse.habit', detailType: 'HabitCompleted', targets: queue('notification') },
      { name: 'activity-logged-to-notification', source: 'teampulse.tracking', detailType: 'ActivityLogged', targets: queue('notification') },
      { name: 'streak-updated-to-notification', source: 'teampulse.tracking', detailType: 'StreakUpdated', targets: queue('notification') },
      { name: 'badge-awarded-to-notification', source: 'teampulse.challenge', detailType: 'BadgeAwarded', targets: queue('notification') },
      { name: 'challenge-joined-to-notification', source: 'teampulse.challenge', detailType: 'ChallengeJoined', targets: queue('notification') },
      { name: 'challenge-progress-updated-to-notification', source: 'teampulse.challenge', detailType: 'ChallengeProgressUpdated', targets: queue('notification') },
    ]);
    // ActivityLogged reaches all four consumers, one rule each; StreakUpdated and HabitCompleted three.
    assert.equal(router.match('teampulse.tracking', 'ActivityLogged').length, 4);
    assert.equal(router.match('teampulse.tracking', 'StreakUpdated').length, 3);
    assert.equal(router.match('teampulse.habit', 'HabitCompleted').length, 3);
    // Every event the notification worker handles reaches its queue exactly once.
    for (const [source, detailType] of [
      ['teampulse.habit', 'HabitCreated'],
      ['teampulse.habit', 'HabitArchived'],
      ['teampulse.habit', 'HabitCompleted'],
      ['teampulse.tracking', 'ActivityLogged'],
      ['teampulse.tracking', 'StreakUpdated'],
      ['teampulse.challenge', 'ChallengeJoined'],
      ['teampulse.challenge', 'ChallengeProgressUpdated'],
      ['teampulse.challenge', 'BadgeAwarded'],
    ] as const) {
      const queued = router.match(source, detailType).filter((r) => r.targets.some((t) => t.type === 'sqs'));
      assert.equal(queued.length, 1, `${detailType} reaches the notification queue once`);
    }
  });

  it('rejects a schema violation and lists every problem', () => {
    const file = routingFile({ bus: 'other', rules: [{ name: 'Bad Name!', source: 'tracking', detailType: 'x', targets: [] }] });
    assert.throws(() => loadRouting(file), (error: unknown) => {
      assert.ok(error instanceof RoutingFileError);
      assert.ok(error.problems.length >= 4, `expected several problems, got: ${error.problems.join('; ')}`);
      assert.ok(error.problems.some((p) => p.includes('/bus')));
      assert.ok(error.problems.some((p) => p.includes('/rules/0/name')));
      assert.ok(error.problems.some((p) => p.includes('/rules/0/targets')));
      return true;
    });
  });

  it('rejects duplicate rule names, which the schema cannot express', () => {
    const file = routingFile({ bus: 'teampulse', rules: [rule('streaks'), rule('streaks', 'teampulse.habit')] });
    assert.throws(() => loadRouting(file), (error: unknown) => {
      assert.ok(error instanceof RoutingFileError);
      assert.deepEqual(error.problems, ['duplicate rule name "streaks"']);
      return true;
    });
  });

  it('rejects a file that is not JSON', () => {
    assert.throws(() => loadRouting(routingFile('{ not json')), RoutingFileError);
  });

  it('matches on Source and DetailType only', () => {
    const router = loadRouting(
      routingFile({
        bus: 'teampulse',
        rules: [rule('streaks'), rule('challenges'), rule('habits', 'teampulse.habit', 'HabitCompleted')],
      }),
    );

    assert.deepEqual(router.match('teampulse.tracking', 'ActivityLogged').map((r) => r.name), ['streaks', 'challenges']);
    assert.deepEqual(router.match('teampulse.habit', 'HabitCompleted').map((r) => r.name), ['habits']);
    assert.deepEqual(router.match('teampulse.habit', 'ActivityLogged'), []);
    assert.deepEqual(router.match('teampulse.tracking', 'activitylogged'), []);
  });
});

describe('event envelope schema', () => {
  const validate = loadEnvelopeValidator(join(contractsDir, 'envelope.schema.json'));
  const sample = () => ({
    eventId: '5f0c3c4e-0b52-4b8e-9a51-1f6f2b0e4a11',
    schemaVersion: 1,
    occurredAt: '2026-11-24T10:15:00Z',
    correlationId: 'demo-123',
    traceparent: '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01',
    data: { activityType: 'walk', status: 'done' },
  });

  it('accepts a well-formed envelope', () => {
    assert.deepEqual(validate(sample()), []);
  });

  it('rejects an envelope with no eventId', () => {
    const { eventId: _, ...envelope } = sample();
    assert.ok(validate(envelope).some((p) => p.includes('eventId')));
  });

  it('rejects a malformed correlationId', () => {
    assert.ok(validate({ ...sample(), correlationId: 'bad id!' }).some((p) => p.includes('/correlationId')));
  });

  it('rejects an extra top-level field', () => {
    assert.ok(validate({ ...sample(), note: 'free text' }).some((p) => p.includes('note')));
  });

  it('rejects an eventId that is not a UUID', () => {
    assert.ok(validate({ ...sample(), eventId: 'not-a-uuid' }).some((p) => p.includes('/eventId')));
  });
});
