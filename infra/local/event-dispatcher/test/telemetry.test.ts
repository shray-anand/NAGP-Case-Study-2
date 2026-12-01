// Telemetry for deliveries and hosted functions (specs/004-event-pipeline-streaks tasks T056,
// research R11). This file registers global providers, so it runs in its own process (node --test
// isolates files).
import assert from 'node:assert/strict';
import { after, before, describe, it } from 'node:test';
import { SpanKind } from '@opentelemetry/api';
import { InMemoryLogRecordExporter } from '@opentelemetry/sdk-logs';
import { InMemorySpanExporter } from '@opentelemetry/sdk-trace';
import { createLogger, startWorkSpan } from '@teampulse/lambda-shared';
import { log } from '../src/log.ts';
import { initTelemetry, type Telemetry } from '../src/telemetry.ts';
import { accepted, deliverer } from './support.ts';

const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736';
const PARENT_SPAN_ID = '00f067aa0ba902b7';
const TRACEPARENT = `00-${TRACE_ID}-${PARENT_SPAN_ID}-01`;

describe('initTelemetry', () => {
  const spans = new InMemorySpanExporter();
  const logRecords = new InMemoryLogRecordExporter();
  let telemetry: Telemetry;
  const stdoutWrite = process.stdout.write.bind(process.stdout);

  before(() => {
    // Keep the exported entries off the test output.
    process.stdout.write = (() => true) as typeof process.stdout.write;
    telemetry = initTelemetry({ spanExporter: spans, logExporter: logRecords });
  });

  after(async () => {
    await telemetry.shutdown();
    process.stdout.write = stdoutWrite;
  });

  it('a delivery is a deliver span whose parent is the envelope\'s traceparent', async () => {
    const { deliverer: d } = deliverer({ 'streak-processor': async () => {} });
    d.deliver(accepted(['streak-processor'], { traceparent: TRACEPARENT }));
    await d.idle();

    const deliver = spans.getFinishedSpans().find((s) => s.name === 'deliver ActivityLogged');
    assert.ok(deliver);
    assert.equal(deliver.kind, SpanKind.PRODUCER);
    assert.equal(deliver.spanContext().traceId, TRACE_ID);
    assert.equal(deliver.parentSpanContext?.spanId, PARENT_SPAN_ID);
    assert.equal(deliver.resource.attributes['service.name'], 'event-dispatcher');
  });

  it('a hosted function\'s spans and logs carry its own service.name and the trace', () => {
    const work = startWorkSpan('streak-processor', 'process ActivityLogged', TRACEPARENT);
    createLogger('streak-processor').child({ traceId: work.traceId, spanId: work.spanId }).log('Information', 'Processed', {
      eventName: 'event_processed',
    });
    work.end();

    const span = spans.getFinishedSpans().find((s) => s.name === 'process ActivityLogged');
    assert.equal(span?.resource.attributes['service.name'], 'streak-processor');
    assert.equal(work.traceId, TRACE_ID);
    assert.notEqual(work.spanId, PARENT_SPAN_ID);
    assert.equal(work.traceparent, `00-${TRACE_ID}-${work.spanId}-01`);

    const record = logRecords.getFinishedLogRecords().find((r) => r.attributes.eventName === 'event_processed');
    assert.ok(record);
    assert.equal(record.resource.attributes['service.name'], 'streak-processor');
    assert.equal(record.body, 'Processed');
    assert.equal(record.spanContext?.traceId, TRACE_ID);
  });

  it('the dispatcher\'s own log entries are exported as event-dispatcher', () => {
    log('Information', 'routing', 'Loaded 1 routing rule(s)', { eventName: 'test_entry' });
    const record = logRecords.getFinishedLogRecords().find((r) => r.attributes.eventName === 'test_entry');
    assert.equal(record?.resource.attributes['service.name'], 'event-dispatcher');
  });
});

describe('without an endpoint', () => {
  it('registers nothing', async () => {
    const telemetry = initTelemetry({});
    await telemetry.shutdown();
  });
});
