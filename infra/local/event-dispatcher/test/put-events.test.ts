// PutEvents subset (contracts/event-dispatcher-putevents.md, data-model.md section 7).
import { afterEach, beforeEach, describe, it } from 'node:test';
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { setLogSink } from '../src/log.ts';
import { handlePutEvents, type PutEventsResponse } from '../src/put-events.ts';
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

let logs: Array<Record<string, unknown>> = [];
let rawLogs: string[] = [];
beforeEach(() => {
  logs = [];
  rawLogs = [];
  setLogSink((line) => {
    rawLogs.push(line);
    logs.push(JSON.parse(line) as Record<string, unknown>);
  });
});
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const envelope = (overrides: Record<string, unknown> = {}) =>
  JSON.stringify({
    eventId: randomUUID(),
    schemaVersion: 1,
    occurredAt: '2026-11-24T10:15:00Z',
    correlationId: 'corr-42',
    data: { secretWellnessDetail: 'should-never-be-logged' },
    ...overrides,
  });

const entry = (overrides: Record<string, unknown> = {}) => ({
  Source: 'teampulse.tracking',
  DetailType: 'ActivityLogged',
  Detail: envelope(),
  EventBusName: 'teampulse',
  ...overrides,
});

function put(entries: unknown[]): PutEventsResponse {
  return handlePutEvents(TARGET, JSON.stringify({ Entries: entries }), router);
}

function body(response: PutEventsResponse) {
  return response.body as { FailedEntryCount: number; Entries: Array<{ EventId?: string; ErrorCode?: string; ErrorMessage?: string }> };
}

describe('request-level errors', () => {
  it('rejects an empty batch with ValidationException', () => {
    const response = put([]);
    assert.equal(response.status, 400);
    assert.equal((response.body as { __type: string }).__type, 'ValidationException');
  });

  it('rejects 11 entries with ValidationException', () => {
    const response = put(Array.from({ length: 11 }, () => entry()));
    assert.equal(response.status, 400);
    assert.equal((response.body as { __type: string }).__type, 'ValidationException');
  });

  it('accepts 10 entries', () => {
    assert.equal(put(Array.from({ length: 10 }, () => entry())).status, 200);
  });

  it('rejects a body that is not JSON with SerializationException', () => {
    const response = handlePutEvents(TARGET, '{"Entries": [', router);
    assert.equal(response.status, 400);
    assert.equal((response.body as { __type: string }).__type, 'SerializationException');
  });

  it('rejects an unknown X-Amz-Target with UnknownOperationException', () => {
    const response = handlePutEvents('AWSEvents.ListRules', JSON.stringify({ Entries: [entry()] }), router);
    assert.equal(response.status, 400);
    assert.equal((response.body as { __type: string }).__type, 'UnknownOperationException');
  });
});

describe('entry errors', () => {
  const cases: Array<[string, Record<string, unknown>, string]> = [
    ['missing Source', { Source: undefined }, 'InvalidArgument'],
    ['empty DetailType', { DetailType: '' }, 'InvalidArgument'],
    ['Source over 256 characters', { Source: 'a'.repeat(257) }, 'InvalidArgument'],
    ['DetailType over 128 characters', { DetailType: 'a'.repeat(129) }, 'InvalidArgument'],
    ['missing Detail', { Detail: undefined }, 'InvalidArgument'],
    ['unknown bus', { EventBusName: 'default' }, 'InvalidArgument'],
    ['Detail that is not JSON', { Detail: 'not json' }, 'MalformedDetail'],
    ['Detail that is a JSON array', { Detail: '[1,2]' }, 'MalformedDetail'],
    ['Detail that is a JSON string', { Detail: '"text"' }, 'MalformedDetail'],
    ['entry over 256 KB', { Detail: JSON.stringify({ blob: 'x'.repeat(262_144) }) }, 'EntryTooLarge'],
  ];

  for (const [name, overrides, code] of cases) {
    it(`${name} gives ${code}`, () => {
      const result = body(put([entry(overrides)]));
      assert.equal(result.FailedEntryCount, 1);
      assert.equal(result.Entries[0]?.ErrorCode, code);
      assert.ok(result.Entries[0]?.ErrorMessage);
    });
  }

  it('accepts a bus ARN that ends in :event-bus/teampulse', () => {
    const result = body(put([entry({ EventBusName: 'arn:aws:events:eu-west-1:123456789012:event-bus/teampulse' })]));
    assert.equal(result.FailedEntryCount, 0);
  });

  it('accepts an entry with no EventBusName', () => {
    assert.equal(body(put([entry({ EventBusName: undefined })])).FailedEntryCount, 0);
  });
});

describe('results', () => {
  it('keeps request order, gives accepted entries a UUID EventId and counts failures', () => {
    const result = body(put([entry(), entry({ Detail: 'not json' }), entry({ Source: 'teampulse.habit' })]));

    assert.equal(result.FailedEntryCount, 1);
    assert.equal(result.Entries.length, 3);
    assert.match(result.Entries[0]?.EventId ?? '', /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
    assert.equal(result.Entries[1]?.ErrorCode, 'MalformedDetail');
    assert.equal(result.Entries[1]?.EventId, undefined);
    assert.ok(result.Entries[2]?.EventId);
    assert.notEqual(result.Entries[0]?.EventId, result.Entries[2]?.EventId);
  });
});

describe('logs', () => {
  it('logs event_routed with the matched rules and envelope metadata', () => {
    const eventId = randomUUID();
    put([entry({ Detail: envelope({ eventId }) })]);

    const routed = logs.filter((l) => l.eventName === 'event_routed');
    assert.equal(routed.length, 1);
    assert.equal(routed[0]?.envelopeEventId, eventId);
    assert.equal(routed[0]?.correlationId, 'corr-42');
    assert.equal(routed[0]?.source, 'teampulse.tracking');
    assert.equal(routed[0]?.detailType, 'ActivityLogged');
    assert.deepEqual(routed[0]?.rules, ['streaks']);
    assert.equal(routed[0]?.service, 'event-dispatcher');
    assert.equal(routed[0]?.category, 'routing');
  });

  it('logs event_unrouted when no rule matches', () => {
    put([entry({ Source: 'teampulse.habit', DetailType: 'HabitCompleted' })]);

    const unrouted = logs.filter((l) => l.eventName === 'event_unrouted');
    assert.equal(unrouted.length, 1);
    assert.equal(unrouted[0]?.source, 'teampulse.habit');
    assert.equal(unrouted[0]?.detailType, 'HabitCompleted');
    assert.ok(unrouted[0]?.envelopeEventId);
  });

  it('omits correlationId when the detail has none', () => {
    put([entry({ Detail: JSON.stringify({ hello: 'world' }) })]);

    const routed = logs.find((l) => l.eventName === 'event_routed');
    assert.ok(routed);
    assert.equal('correlationId' in routed, false);
    assert.equal('envelopeEventId' in routed, false);
  });

  it('logs event_rejected with errorCode, source and detailType', () => {
    put([entry({ Detail: 'not json' })]);

    const rejected = logs.filter((l) => l.eventName === 'event_rejected');
    assert.equal(rejected.length, 1);
    assert.equal(rejected[0]?.errorCode, 'MalformedDetail');
    assert.equal(rejected[0]?.source, 'teampulse.tracking');
    assert.equal(rejected[0]?.detailType, 'ActivityLogged');
  });

  it('never logs the event data', () => {
    put([entry(), entry({ Source: 'teampulse.habit' }), entry({ Detail: envelope({ eventId: 'x' }) + ' trailing' })]);

    assert.ok(rawLogs.length >= 3);
    for (const line of rawLogs) {
      assert.equal(line.includes('should-never-be-logged'), false, line);
      assert.equal(line.includes('secretWellnessDetail'), false, line);
    }
  });
});
