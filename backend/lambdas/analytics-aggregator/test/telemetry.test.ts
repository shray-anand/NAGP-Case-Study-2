// Logs and traces carry the correlation ID and nothing private (task T044; FR-032, FR-033,
// data-model.md section 12). Runs on the shared module's in-memory document client, so it needs no
// Docker.
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, describe, it } from 'node:test';
import { setLogSink, type LogEntry } from '@teampulse/lambda-shared';
import { FakeDocumentClient, FakeEventBridge, FakeSqs } from '../../shared/test/fakes.ts';
import { createAnalyticsAggregator, TEAM_TABLE_SETTING } from '../src/handler.ts';
import { TRACE_ID, activityLogged, busEvent, day, newMember, streakUpdated } from './harness.ts';

const logs: LogEntry[] = [];
setLogSink((entry) => logs.push(entry));
after(() => setLogSink(undefined));

/** What an entry may never hold (data-model.md section 12). */
const NEVER = ['exercise', 'hydration', 'sleep', 'nutrition', 'mindfulness', '"done"', '"missed"'];

function aggregator(overrides: { teamTableName?: string } = { teamTableName: 'team' }) {
  const sqs = new FakeSqs();
  const handler = createAnalyticsAggregator({
    // The fake client applies Puts only: these tests deliver events that write Puts or nothing.
    db: new FakeDocumentClient().asClient(),
    events: new FakeEventBridge().asClient(),
    sqs: sqs.asClient(),
    settings: { tableName: 'user', deadLetterQueueUrl: 'http://queue/dlq', eventBusName: 'teampulse' },
    ...overrides,
  });
  return { handler, sqs };
}

describe('event_processed', () => {
  it('carries the correlation ID, the trace context, the outcome and IDs only', async () => {
    const { handler } = aggregator();
    const member = newMember();
    const correlationId = `corr-${randomUUID()}`;
    const event = streakUpdated(member, 6, { correlationId });
    await handler(event);
    const entry = logs.find((l) => l.eventName === 'event_processed' && l.correlationId === correlationId);
    assert.ok(entry, 'an event_processed entry under the correlation ID');
    assert.equal(entry.traceId, TRACE_ID);
    assert.match(String(entry.spanId), /^[0-9a-f]{16}$/);
    assert.equal(entry.outcome, 'applied');
    assert.equal(entry.eventId, (event.detail as { eventId: string }).eventId);
    const allowed = new Set([
      'timestamp', 'level', 'service', 'message', 'consumer', 'eventId', 'detailType', 'correlationId', 'traceId', 'spanId',
      'eventName', 'outcome', 'published',
    ]);
    assert.deepEqual(Object.keys(entry).filter((k) => !allowed.has(k)), []);
    const text = JSON.stringify(logs.filter((l) => l.correlationId === correlationId));
    for (const value of [...NEVER, 'longestStreak']) {
      assert.ok(!text.includes(value), `a log entry holds ${value}`);
    }
  });
});

describe('dead-lettered events', () => {
  it('hold no habit name, activity type or status in their log entries', async () => {
    const { handler, sqs } = aggregator();
    const correlationId = `corr-${randomUUID()}`;
    const event = activityLogged(newMember(), { date: day(0), status: 'done', activityType: 'sleep', correlationId });
    const data = (event.detail as { data: Record<string, unknown> }).data;
    data.name = 'Morning run with Alex';
    await handler(event);
    assert.equal(sqs.messages.length, 1);
    const text = JSON.stringify(logs.filter((l) => l.correlationId === correlationId));
    assert.ok(text.includes('event_rejected'));
    for (const value of [...NEVER, 'Morning run']) {
      assert.ok(!text.includes(value), `a log entry holds ${value}`);
    }
  });

  it(`a missing ${TEAM_TABLE_SETTING} makes an ActivityLogged reject, so the platform retries and dead-letters it`, async () => {
    const saved = process.env[TEAM_TABLE_SETTING];
    delete process.env[TEAM_TABLE_SETTING];
    try {
      const { handler } = aggregator({});
      await assert.rejects(handler(activityLogged(newMember(), { date: day(0), status: 'done' })), { name: 'MissingSettingError' });
      // Events that never touch the team table still process.
      await handler(busEvent('teampulse.tracking', 'StreakUpdated', { userId: randomUUID(), teamId: randomUUID(), habitId: randomUUID(), currentStreak: 0, longestStreak: 0 }));
    } finally {
      if (saved !== undefined) {
        process.env[TEAM_TABLE_SETTING] = saved;
      }
    }
  });
});
