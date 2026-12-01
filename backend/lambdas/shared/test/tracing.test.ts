// Trace propagation through a consumer (tasks T055, FR-010, research R11). This file registers a
// global tracer provider, so it runs in its own process (node --test isolates files).
import assert from 'node:assert/strict';
import { randomUUID } from 'node:crypto';
import { after, before, describe, it } from 'node:test';
import { context, trace } from '@opentelemetry/api';
import { AsyncLocalStorageContextManager } from '@opentelemetry/context-async-hooks';
import { InMemorySpanExporter, SimpleSpanProcessor, TracerProvider } from '@opentelemetry/sdk-trace';
import activityLoggedSchema from '../../../../contracts/events/activity-logged.schema.json' with { type: 'json' };
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import { createConsumer, parseTraceparent, setLogSink, startWorkSpan, type LogEntry } from '../src/index.ts';
import { FakeDocumentClient, FakeEventBridge, FakeSqs } from './fakes.ts';

const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736';
const PARENT_SPAN_ID = '00f067aa0ba902b7';
const INCOMING = `00-${TRACE_ID}-${PARENT_SPAN_ID}-01`;

function activityLogged() {
  return {
    version: '0',
    id: randomUUID(),
    'detail-type': 'ActivityLogged',
    source: 'teampulse.tracking',
    detail: {
      eventId: randomUUID(),
      schemaVersion: 1,
      occurredAt: '2026-11-30T10:00:00Z',
      correlationId: 'trace-test',
      traceparent: INCOMING,
      data: {
        activityId: randomUUID(),
        habitId: randomUUID(),
        userId: randomUUID(),
        teamId: randomUUID(),
        activityType: 'sleep',
        status: 'done',
        previousStatus: null,
        activityDate: '2026-11-30',
      },
    },
  };
}

function consumer(bus: FakeEventBridge) {
  return createConsumer<{ userId: string; teamId: string; habitId: string }>(
    {
      name: 'trace-consumer',
      accepts: [{ source: 'teampulse.tracking', detailType: 'ActivityLogged', schemaVersion: 1, schema: activityLoggedSchema }],
      publishes: [{ source: 'teampulse.tracking', detailType: 'StreakUpdated', schemaVersion: 1, schema: streakUpdatedSchema }],
      process: async (event) => ({
        writes: [],
        publish: [
          {
            source: 'teampulse.tracking',
            detailType: 'StreakUpdated',
            schemaVersion: 1,
            data: { userId: event.data.userId, teamId: event.data.teamId, habitId: event.data.habitId, currentStreak: 1, longestStreak: 1 },
          },
        ],
        outcome: 'applied',
      }),
    },
    {
      db: new FakeDocumentClient().asClient(),
      events: bus.asClient(),
      sqs: new FakeSqs().asClient(),
      settings: { tableName: 't', deadLetterQueueUrl: 'http://q', eventBusName: 'teampulse' },
    },
  );
}

describe('without a tracing SDK (as in AWS)', () => {
  it('passes the incoming traceparent through unchanged, so the trace ID still flows', () => {
    const work = startWorkSpan('no-sdk', 'process ActivityLogged', INCOMING);
    assert.equal(work.traceparent, INCOMING);
    assert.equal(work.traceId, TRACE_ID);
    work.end();
  });

  it('with no incoming traceparent, the outgoing envelope has none either', () => {
    const work = startWorkSpan('no-sdk', 'process ActivityLogged', undefined);
    assert.equal(work.traceparent, undefined);
    assert.equal(work.traceId, undefined);
    work.end();
  });

  it('rejects malformed traceparents', () => {
    for (const value of ['', '01-' + TRACE_ID + '-' + PARENT_SPAN_ID + '-01', `00-${'0'.repeat(32)}-${PARENT_SPAN_ID}-01`, 'nope']) {
      assert.equal(parseTraceparent(value), undefined, value);
    }
  });
});

describe('with a tracing SDK (as the local dispatcher registers)', () => {
  const exporter = new InMemorySpanExporter();
  const provider = new TracerProvider({ spanProcessors: [new SimpleSpanProcessor({ exporter })] });

  before(() => {
    context.setGlobalContextManager(new AsyncLocalStorageContextManager().enable());
    trace.setGlobalTracerProvider(provider);
  });

  after(async () => {
    await provider.shutdown();
    trace.disable();
    context.disable();
  });

  it('the process span is a child of the incoming traceparent, and the outgoing envelope carries its context', async () => {
    const bus = new FakeEventBridge();
    const logs: LogEntry[] = [];
    setLogSink((entry) => logs.push(entry));
    try {
      await consumer(bus)(activityLogged());
    } finally {
      setLogSink(undefined);
    }

    const span = exporter.getFinishedSpans().find((s) => s.name === 'process ActivityLogged');
    assert.ok(span);
    assert.equal(span.spanContext().traceId, TRACE_ID);
    assert.equal(span.parentSpanContext?.spanId, PARENT_SPAN_ID);
    assert.equal(span.instrumentationScope.name, 'trace-consumer');

    const envelope = JSON.parse(bus.entries[0]!.Detail) as { traceparent: string };
    assert.equal(envelope.traceparent, `00-${TRACE_ID}-${span.spanContext().spanId}-01`);

    for (const entry of logs) {
      assert.equal(entry.traceId, TRACE_ID);
      assert.equal(entry.spanId, span.spanContext().spanId);
    }
  });
});
