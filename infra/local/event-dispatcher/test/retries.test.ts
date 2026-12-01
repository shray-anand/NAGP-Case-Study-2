// Retries and dead-lettering (specs/004-event-pipeline-streaks tasks T047, data-model.md section 7,
// research R3).
import assert from 'node:assert/strict';
import { createServer, type Server } from 'node:http';
import { createHash, randomUUID } from 'node:crypto';
import { after, afterEach, before, beforeEach, describe, it } from 'node:test';
import { MAX_ERROR_MESSAGE_LENGTH } from '@teampulse/lambda-shared';
import { setLogSink } from '../src/log.ts';
import { accepted, deliverer } from './support.ts';

let logs: Array<Record<string, unknown>> = [];
beforeEach(() => {
  logs = [];
  setLogSink((line) => logs.push(JSON.parse(line) as Record<string, unknown>));
});
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const named = (name: string) => logs.filter((l) => l.eventName === name);
const tick = () => new Promise((resolve) => setImmediate(resolve));

describe('retries', () => {
  it('retries after base × 2^(attempt−1) and delivers on attempt 3', async () => {
    let calls = 0;
    const { deliverer: d, clock, deadLetters } = deliverer({
      'streak-processor': async () => {
        calls++;
        if (calls < 3) {
          throw new Error('DynamoDB unavailable');
        }
      },
    });
    d.deliver(accepted());
    await d.idle();
    assert.equal(calls, 1);
    assert.deepEqual(clock.pending, [2000]);

    clock.advance(1999);
    await d.idle();
    assert.equal(calls, 1);
    clock.advance(1);
    await d.idle();
    assert.equal(calls, 2);
    assert.deepEqual(clock.pending, [4000]);

    clock.advance(4000);
    await d.idle();
    assert.equal(calls, 3);
    assert.equal(deadLetters.length, 0);
    assert.deepEqual(named('event_retry_scheduled').map((l) => [l.attempt, l.delayMs]), [[2, 2000], [3, 4000]]);
    assert.deepEqual(named('event_delivered').map((l) => l.attempt), [3]);
  });

  it('dead-letters after the last retry, with the original event and Lambda\'s attributes', async () => {
    const { deliverer: d, clock, deadLetters } = deliverer({
      'streak-processor': async () => {
        throw new Error('x'.repeat(5000));
      },
    });
    const entry = accepted();
    d.deliver(entry);
    await d.idle();
    clock.advance(2000);
    await d.idle();
    clock.advance(4000);
    await d.idle();

    assert.equal(deadLetters.length, 1);
    const letter = deadLetters[0]!;
    assert.equal(letter.functionName, 'streak-processor');
    assert.equal(letter.event.id, entry.busEventId);
    assert.deepEqual(letter.event.detail, entry.detail);
    assert.equal(letter.reason.errorCode, '200');
    assert.match(letter.reason.requestId, /^[0-9a-f-]{36}$/);
    assert.ok(letter.reason.errorMessage.startsWith('Error: xxx'));
    const dead = named('event_dead_lettered');
    assert.equal(dead.length, 1);
    assert.equal(dead[0]!.errorCode, '200');
    assert.equal(dead[0]!.eventId, entry.detail.eventId);
  });

  it('a timeout dead-letters with ErrorCode "Timeout"', async () => {
    const { deliverer: d, deadLetters } = deliverer(
      { 'streak-processor': () => new Promise(() => {}) },
      { invokeTimeoutMs: 20, retryAttempts: 0 },
    );
    d.deliver(accepted());
    await d.idle();
    assert.equal(deadLetters[0]?.reason.errorCode, 'Timeout');
  });

  it('DELIVERY_RETRY_ATTEMPTS=0 dead-letters after one attempt', async () => {
    let calls = 0;
    const { deliverer: d, deadLetters, clock } = deliverer(
      {
        'streak-processor': async () => {
          calls++;
          throw new Error('no');
        },
      },
      { retryAttempts: 0 },
    );
    d.deliver(accepted());
    await d.idle();
    assert.equal(calls, 1);
    assert.equal(deadLetters.length, 1);
    assert.deepEqual(clock.pending, []);
  });

  it('another event is delivered at once while one waits to retry (US3-5)', async () => {
    const seen: string[] = [];
    const { deliverer: d } = deliverer({
      'streak-processor': async (event) => {
        const id = (event as { detail: { correlationId: string } }).detail.correlationId;
        seen.push(id);
        if (id === 'failing') {
          throw new Error('fails');
        }
      },
    });
    d.deliver(accepted(['streak-processor'], { correlationId: 'failing' }));
    await d.idle();
    d.deliver(accepted(['streak-processor'], { correlationId: 'healthy' }));
    await d.idle();
    assert.deepEqual(seen, ['failing', 'healthy']);
    assert.equal(named('event_delivered').length, 1);
  });

  it('logs dead_letter_send_failed when the queue is unreachable', async () => {
    const { deliverer: d } = deliverer(
      { 'streak-processor': async () => Promise.reject(new Error('no')) },
      {
        retryAttempts: 0,
        deadLetter: async () => {
          throw Object.assign(new Error('down'), { name: 'NetworkingError' });
        },
      },
    );
    d.deliver(accepted());
    await d.idle();
    await tick();
    assert.equal(named('dead_letter_send_failed')[0]?.errorCode, 'NetworkingError');
  });
});

describe('the real streak-processor, end to end (US3 Independent Test)', () => {
  // A stand-in SQS endpoint that records SendMessage calls (SQS JSON protocol).
  const sqsMessages: Array<Record<string, unknown>> = [];
  let sqs: Server;

  before(async () => {
    sqs = createServer((req, res) => {
      let body = '';
      req.on('data', (chunk: Buffer) => (body += chunk.toString('utf8')));
      req.on('end', () => {
        const input = JSON.parse(body) as { MessageBody: string };
        sqsMessages.push(input);
        res.writeHead(200, { 'Content-Type': 'application/x-amz-json-1.0' });
        // The SDK verifies the body checksum, so the stand-in returns a real one.
        const md5 = createHash('md5').update(input.MessageBody).digest('hex');
        res.end(JSON.stringify({ MessageId: randomUUID(), MD5OfMessageBody: md5 }));
      });
    });
    await new Promise<void>((resolve) => sqs.listen(0, '127.0.0.1', resolve));
    const port = (sqs.address() as { port: number }).port;
    Object.assign(process.env, {
      AWS_REGION: 'us-east-1',
      AWS_ACCESS_KEY_ID: 'local',
      AWS_SECRET_ACCESS_KEY: 'local',
      // Nothing listens on port 9: every DynamoDB call fails, as when the store is down.
      AWS_ENDPOINT_URL_DYNAMODB: 'http://127.0.0.1:9',
      AWS_ENDPOINT_URL_SQS: `http://127.0.0.1:${port}`,
      AWS_ENDPOINT_URL_EVENTBRIDGE: 'http://127.0.0.1:9',
      AWS_MAX_ATTEMPTS: '1',
      EVENT_BUS_NAME: 'teampulse',
      STREAK_PROCESSOR_TABLE_NAME: 'tracking-streaks',
      STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL: `http://127.0.0.1:${port}/000000000000/streak-processor-dlq`,
    });
  });

  after(() => new Promise<void>((resolve) => sqs.close(() => resolve())));

  const activityLogged = (data: Record<string, unknown>) =>
    accepted(['streak-processor'], {
      data: {
        activityId: randomUUID(),
        habitId: randomUUID(),
        userId: randomUUID(),
        teamId: randomUUID(),
        activityType: 'hydration',
        status: 'done',
        previousStatus: null,
        activityDate: '2026-11-30',
        ...data,
      },
    });

  it('a valid event with the store down is attempted three times, then dead-lettered with "200"', async () => {
    const { handler } = await import('@teampulse/streak-processor');
    const { deliverer: d, clock, deadLetters } = deliverer(
      { 'streak-processor': handler as never },
      { retryBaseDelayMs: 100 },
    );
    d.deliver(activityLogged({}));
    await d.idle();
    clock.advance(100);
    await d.idle();
    clock.advance(200);
    await d.idle();

    assert.equal(named('event_delivery_failed').length, 3);
    assert.equal(deadLetters.length, 1);
    assert.equal(deadLetters[0]!.reason.errorCode, '200');
    assert.ok(deadLetters[0]!.reason.errorMessage.length <= MAX_ERROR_MESSAGE_LENGTH);
  });

  it('a schema-invalid event is dead-lettered by the handler itself, after one attempt', async () => {
    const { handler } = await import('@teampulse/streak-processor');
    const { deliverer: d, clock, deadLetters } = deliverer({ 'streak-processor': handler as never });
    sqsMessages.length = 0;
    d.deliver(activityLogged({ activityType: 'walk' }));
    await d.idle();

    assert.deepEqual(clock.pending, []);
    assert.equal(deadLetters.length, 0);
    assert.equal(named('event_delivered').length, 1);
    assert.equal(sqsMessages.length, 1);
    const attributes = sqsMessages[0]!.MessageAttributes as Record<string, { StringValue: string }>;
    assert.equal(attributes.ErrorCode?.StringValue, 'InvalidEvent');
    assert.match(attributes.ErrorMessage?.StringValue ?? '', /activityType/);
  });
});
