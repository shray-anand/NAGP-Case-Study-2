// In-process delivery (specs/004-event-pipeline-streaks tasks T008, contracts/dispatcher-delivery.md).
import assert from 'node:assert/strict';
import { afterEach, beforeEach, describe, it } from 'node:test';
import { setLogSink } from '../src/log.ts';
import { handlePutEvents } from '../src/put-events.ts';
import { createRouter } from '../src/routing.ts';
import { accepted, deliverer } from './support.ts';

let logs: Array<Record<string, unknown>> = [];
beforeEach(() => {
  logs = [];
  setLogSink((line) => logs.push(JSON.parse(line) as Record<string, unknown>));
});
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const named = (name: string) => logs.filter((l) => l.eventName === name);

describe('PutEvents hands accepted entries to delivery', () => {
  const router = createRouter([
    {
      name: 'activity-logged-to-streak-processor',
      source: 'teampulse.tracking',
      detailType: 'ActivityLogged',
      targets: [{ type: 'lambda', function: 'streak-processor' }],
    },
  ]);
  const entry = (detailType: string, source = 'teampulse.tracking') => ({
    Source: source,
    DetailType: detailType,
    Detail: JSON.stringify({ eventId: 'e1', schemaVersion: 1, occurredAt: '2026-11-30T10:00:00Z', correlationId: 'c', data: {} }),
  });

  it('returns a matched entry with its Lambda targets, and leaves unmatched entries out', () => {
    const result = handlePutEvents(
      'AWSEvents.PutEvents',
      JSON.stringify({ Entries: [entry('ActivityLogged'), entry('HabitCreated', 'teampulse.habit')] }),
      router,
    );
    const body = result.body as { Entries: Array<{ EventId: string }> };
    assert.equal(result.accepted?.length, 1);
    assert.deepEqual(result.accepted?.[0]?.functions, ['streak-processor']);
    assert.equal(result.accepted?.[0]?.busEventId, body.Entries[0]?.EventId);
    assert.equal(result.accepted?.[0]?.detail.eventId, 'e1');
  });
});

describe('Deliverer', () => {
  it('calls the handler with the EventBridge-shaped event and a Lambda context', async () => {
    const calls: Array<{ event: Record<string, unknown>; context: { functionName: string; awsRequestId: string } }> = [];
    const { deliverer: d } = deliverer({
      'streak-processor': async (event, context) => {
        calls.push({ event: event as Record<string, unknown>, context });
      },
    });
    const entry = accepted();
    d.deliver(entry);
    await d.idle();

    assert.equal(calls.length, 1);
    assert.deepEqual(calls[0]!.event, {
      version: '0',
      id: entry.busEventId,
      'detail-type': 'ActivityLogged',
      source: 'teampulse.tracking',
      account: '000000000000',
      time: '2026-11-30T10:00:01Z',
      region: 'us-east-1',
      resources: [],
      detail: entry.detail,
    });
    assert.equal(calls[0]!.context.functionName, 'streak-processor');
    assert.match(calls[0]!.context.awsRequestId, /^[0-9a-f-]{36}$/);

    const delivered = named('event_delivered');
    assert.equal(delivered.length, 1);
    assert.equal(delivered[0]!.function, 'streak-processor');
    assert.equal(delivered[0]!.eventId, entry.detail.eventId);
    assert.equal(delivered[0]!.correlationId, 'corr-1');
    assert.equal(delivered[0]!.attempt, 1);
    assert.ok(!JSON.stringify(logs).includes('should-never-be-logged'));
  });

  it('delivers to every target independently: a slow target delays no other', async () => {
    const order: string[] = [];
    let releaseSlow: () => void = () => {};
    const { deliverer: d } = deliverer({
      slow: () => new Promise<void>((resolve) => {
        releaseSlow = () => {
          order.push('slow');
          resolve();
        };
      }),
      fast: async () => {
        order.push('fast');
      },
    });
    d.deliver(accepted(['slow', 'fast']));
    d.deliver(accepted(['fast']));
    await new Promise((resolve) => setImmediate(resolve));
    assert.deepEqual(order, ['fast', 'fast']);
    releaseSlow();
    await d.idle();
    assert.deepEqual(order, ['fast', 'fast', 'slow']);
  });

  it('runs at most maxConcurrency handlers at once; the rest wait and all are delivered', async () => {
    let running = 0;
    let peak = 0;
    const { deliverer: d } = deliverer(
      {
        'streak-processor': async () => {
          running++;
          peak = Math.max(peak, running);
          await new Promise((resolve) => setTimeout(resolve, 5));
          running--;
        },
      },
      { maxConcurrency: 3 },
    );
    for (let i = 0; i < 10; i++) {
      d.deliver(accepted());
    }
    await d.idle();
    assert.equal(peak, 3);
    assert.equal(named('event_delivered').length, 10);
  });

  it('abandons a handler that never settles after INVOKE_TIMEOUT_MS', async () => {
    const { deliverer: d } = deliverer(
      { 'streak-processor': () => new Promise(() => {}) },
      { invokeTimeoutMs: 30, retryAttempts: 0 },
    );
    d.deliver(accepted());
    await d.idle();
    const failed = named('event_delivery_failed');
    assert.equal(failed.length, 1);
    assert.equal(failed[0]!.errorCode, 'Timeout');
  });
});
