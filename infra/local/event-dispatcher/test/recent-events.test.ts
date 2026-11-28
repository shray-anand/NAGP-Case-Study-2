// GET /_local/events (specs/003-habits-activity-logging contracts/dispatcher-local-events.md).
import { afterEach, beforeEach, describe, it } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { setLogSink } from '../src/log.ts';
import { handlePutEvents } from '../src/put-events.ts';
import { RecentEvents, RECENT_EVENTS_CAPACITY, handleRecentEvents, type RecentEvent } from '../src/recent-events.ts';
import { createRouter } from '../src/routing.ts';

const TARGET = 'AWSEvents.PutEvents';
const router = createRouter([
  {
    name: 'streaks',
    source: 'teampulse.tracking',
    detailType: 'ActivityLogged',
    targets: [{ type: 'lambda', function: 'streak-processor' }],
  },
]);

beforeEach(() => setLogSink(() => {}));
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const entry = (detailType: string, correlationId: string, source = 'teampulse.habit') => ({
  Source: source,
  DetailType: detailType,
  Detail: JSON.stringify({
    eventId: randomUUID(),
    schemaVersion: 1,
    occurredAt: '2026-11-28T10:15:00Z',
    correlationId,
    data: { habitId: randomUUID() },
  }),
  EventBusName: 'teampulse',
});

function put(store: RecentEvents, entries: unknown[]) {
  return handlePutEvents(TARGET, JSON.stringify({ Entries: entries }), router, store);
}

function query(store: RecentEvents, search: string) {
  const result = handleRecentEvents(new URLSearchParams(search), store);
  return { status: result.status, body: result.body as { events?: RecentEvent[]; message?: string } };
}

describe('recording', () => {
  it('lists accepted entries newest first, with every documented field', () => {
    const store = new RecentEvents();
    const first = put(store, [entry('HabitCreated', 'corr-1')]);
    put(store, [entry('ActivityLogged', 'corr-2', 'teampulse.tracking')]);

    const { status, body } = query(store, '');
    assert.equal(status, 200);
    const [newest, oldest] = body.events!;
    assert.equal(body.events!.length, 2);
    assert.ok(newest && oldest);
    assert.equal(newest.detailType, 'ActivityLogged');
    assert.equal(oldest.detailType, 'HabitCreated');
    assert.deepEqual(Object.keys(newest).sort(), ['detail', 'detailType', 'eventBusEventId', 'receivedAt', 'rules', 'source']);
    assert.equal(newest.source, 'teampulse.tracking');
    assert.deepEqual(newest.rules, ['streaks']);
    assert.deepEqual(oldest.rules, []);
    assert.equal(oldest.detail.correlationId, 'corr-1');
    assert.ok(!Number.isNaN(Date.parse(newest.receivedAt)));
    const returned = (first.body as { Entries: Array<{ EventId: string }> }).Entries[0]?.EventId;
    assert.equal(oldest.eventBusEventId, returned);
  });

  it('never lists rejected entries', () => {
    const store = new RecentEvents();
    put(store, [entry('HabitCreated', 'corr-1'), { ...entry('HabitCreated', 'corr-1'), Detail: 'not json' }]);

    assert.equal(query(store, '').body.events!.length, 1);
  });

  it('keeps only the newest 500 entries', () => {
    const store = new RecentEvents();
    for (let i = 0; i < RECENT_EVENTS_CAPACITY + 20; i++) {
      put(store, [entry('HabitCreated', `corr-${i}`)]);
    }

    const events = query(store, 'limit=500').body.events!;
    assert.equal(events.length, RECENT_EVENTS_CAPACITY);
    assert.equal(events[0]?.detail.correlationId, `corr-${RECENT_EVENTS_CAPACITY + 19}`);
    assert.equal(events.at(-1)!.detail.correlationId, 'corr-20');
  });
});

describe('filters', () => {
  it('filters by correlationId and by detailType, alone and together', () => {
    const store = new RecentEvents();
    put(store, [entry('HabitCreated', 'corr-a'), entry('HabitArchived', 'corr-a'), entry('HabitCreated', 'corr-b')]);

    assert.equal(query(store, 'correlationId=corr-a').body.events!.length, 2);
    assert.equal(query(store, 'detailType=HabitCreated').body.events!.length, 2);
    const both = query(store, 'correlationId=corr-a&detailType=HabitCreated').body.events!;
    assert.equal(both.length, 1);
    assert.equal(both[0]?.detail.correlationId, 'corr-a');
    assert.equal(query(store, 'correlationId=nobody').body.events!.length, 0);
  });

  it('returns 100 entries by default', () => {
    const store = new RecentEvents();
    for (let i = 0; i < 120; i++) {
      put(store, [entry('HabitCreated', 'corr')]);
    }

    assert.equal(query(store, '').body.events!.length, 100);
    assert.equal(query(store, 'limit=7').body.events!.length, 7);
  });

  for (const bad of ['limit=0', 'limit=501', 'limit=ten', 'limit=1.5', 'correlationId=', 'detailType=']) {
    it(`answers 400 for ${bad}`, () => {
      const { status, body } = query(new RecentEvents(), bad);
      assert.equal(status, 400);
      assert.equal(typeof body.message, 'string');
    });
  }

  it('changes nothing when read', () => {
    const store = new RecentEvents();
    put(store, [entry('HabitCreated', 'corr')]);
    query(store, '');
    query(store, 'limit=1');

    assert.equal(query(store, '').body.events!.length, 1);
  });
});
