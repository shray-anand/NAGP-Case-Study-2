// Queue targets (specs/007-notifications-reminders tasks T020, research R12,
// contracts/queue-delivery.md): the forwarder sends the same EventBridge event a Lambda target
// gets, after PutEvents answers, retrying with the delivery settings.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { afterEach, beforeEach, describe, it } from 'node:test';
import type { SendMessageCommand } from '@aws-sdk/client-sqs';
import { toLambdaEvent } from '../src/delivery.ts';
import { setLogSink } from '../src/log.ts';
import { handlePutEvents } from '../src/put-events.ts';
import { QueueForwarder, checkQueueTargets, queueTargets, queueUrl, type QueueSender } from '../src/queues.ts';
import { createRouter, loadRouting, type RoutingRule } from '../src/routing.ts';
import { FakeClock } from './support.ts';

const here = dirname(fileURLToPath(import.meta.url));
const shippedRouting = join(here, '..', '..', '..', '..', 'contracts', 'events', 'routing.json');
const shippedElasticMq = join(here, '..', '..', 'elasticmq', 'elasticmq.conf');
const QUEUE_URL = 'http://elasticmq:9324/000000000000/notification';

let logs: Array<Record<string, unknown>> = [];
beforeEach(() => {
  logs = [];
  setLogSink((line) => logs.push(JSON.parse(line) as Record<string, unknown>));
});
afterEach(() => setLogSink((line) => process.stdout.write(line + '\n')));

const rules: RoutingRule[] = [
  { name: 'habit-created-to-notification', source: 'teampulse.habit', detailType: 'HabitCreated', targets: [{ type: 'sqs', queue: 'notification' }] },
  {
    name: 'activity-logged-to-both',
    source: 'teampulse.tracking',
    detailType: 'ActivityLogged',
    targets: [{ type: 'lambda', function: 'streak-processor' }, { type: 'sqs', queue: 'notification' }],
  },
  { name: 'activity-logged-to-notification-again', source: 'teampulse.tracking', detailType: 'ActivityLogged', targets: [{ type: 'sqs', queue: 'notification' }] },
  { name: 'streak-updated-to-lambda', source: 'teampulse.tracking', detailType: 'StreakUpdated', targets: [{ type: 'lambda', function: 'challenge-processor' }] },
];
const router = createRouter(rules);

function putEvents(source: string, detailType: string) {
  const detail = { eventId: '6b0f3b9e-6f1c-4b07-9f3e-0c7a1d1c2b3a', schemaVersion: 1, occurredAt: '2026-12-04T10:00:00Z', correlationId: 'corr-q', data: { secret: 'never-logged-value' } };
  return handlePutEvents(
    'AWSEvents.PutEvents',
    JSON.stringify({ Entries: [{ Source: source, DetailType: detailType, Detail: JSON.stringify(detail), EventBusName: 'teampulse' }] }),
    router,
  );
}

class FakeSender implements QueueSender {
  readonly sent: SendMessageCommand[] = [];
  failuresLeft = 0;

  async send(command: SendMessageCommand): Promise<unknown> {
    this.sent.push(command);
    if (this.failuresLeft > 0) {
      this.failuresLeft--;
      throw Object.assign(new Error('connect ECONNREFUSED'), { name: 'NetworkingError' });
    }
    return { MessageId: 'm-1' };
  }
}

function forwarder(sender: QueueSender, clock = new FakeClock()) {
  return {
    clock,
    forwarder: new QueueForwarder({
      sender,
      queueUrls: new Map([['notification', QUEUE_URL]]),
      retryAttempts: 2,
      retryBaseDelayMs: 2000,
      region: 'us-east-1',
      setTimer: clock.setTimer,
    }),
  };
}

describe('queue targets', () => {
  it('lists each queue a routing file targets once', () => {
    assert.deepEqual(queueTargets(router), ['notification']);
    assert.deepEqual(queueTargets(createRouter([rules[3]!])), []);
  });

  it('names the queue URL setting after the queue', () => {
    assert.equal(queueUrl('notification', { NOTIFICATION_QUEUE_URL: ` ${QUEUE_URL} ` }), QUEUE_URL);
    assert.equal(queueUrl('notification', {}), undefined);
    assert.equal(queueUrl('notification', { NOTIFICATION_QUEUE_URL: ' ' }), undefined);
  });

  it('fails startup for a queue target without its URL, naming the setting', () => {
    assert.deepEqual(checkQueueTargets(router, { NOTIFICATION_QUEUE_URL: QUEUE_URL }), []);
    const problems = checkQueueTargets(router, {});
    assert.equal(problems.length, 1);
    assert.match(problems[0]!, /NOTIFICATION_QUEUE_URL/);
  });

  it('every queue the shipped routing file targets is declared in elasticmq.conf with a dead-letter queue', () => {
    const conf = readFileSync(shippedElasticMq, 'utf8');
    for (const queue of queueTargets(loadRouting(shippedRouting))) {
      const block = new RegExp(`\\n\\s*${queue}\\s*\\{[^}]*deadLettersQueue\\s*\\{[^}]*name\\s*=\\s*"([^"]+)"`).exec(conf);
      assert.ok(block, `${queue} is not declared with a dead-letter queue`);
      assert.match(conf, new RegExp(`\\n\\s*${block[1]}\\s*\\{`), `${block[1]} is not declared`);
    }
  });
});

describe('PutEvents with queue targets', () => {
  it('returns an entry that matched only a queue, with its queues and no functions', () => {
    const result = putEvents('teampulse.habit', 'HabitCreated');
    assert.equal(result.status, 200);
    const entry = result.accepted?.[0];
    assert.ok(entry);
    assert.deepEqual(entry.functions, []);
    assert.deepEqual(entry.queues, ['notification']);
  });

  it('lists a queue matched by two rules once, beside the functions', () => {
    const entry = putEvents('teampulse.tracking', 'ActivityLogged').accepted?.[0];
    assert.deepEqual(entry?.functions, ['streak-processor']);
    assert.deepEqual(entry?.queues, ['notification']);
  });

  it('leaves Lambda-only entries unchanged', () => {
    const entry = putEvents('teampulse.tracking', 'StreakUpdated').accepted?.[0];
    assert.deepEqual(entry?.functions, ['challenge-processor']);
    assert.deepEqual(entry?.queues, []);
  });

  it('returns nothing for an entry no rule matched', () => {
    assert.deepEqual(putEvents('teampulse.smoke', 'SmokeProbe').accepted, []);
  });
});

describe('QueueForwarder', () => {
  it('sends the Lambda event body once per queue, with no attributes, and logs event_forwarded', async () => {
    const sender = new FakeSender();
    const { forwarder: f } = forwarder(sender);
    const entry = putEvents('teampulse.tracking', 'ActivityLogged').accepted![0]!;

    f.forward(entry);
    await f.idle();

    assert.equal(sender.sent.length, 1);
    const input = sender.sent[0]!.input;
    assert.equal(input.QueueUrl, QUEUE_URL);
    assert.deepEqual(JSON.parse(input.MessageBody!), toLambdaEvent(entry, 'us-east-1'));
    assert.equal(input.MessageAttributes, undefined);
    const forwarded = logs.filter((l) => l.eventName === 'event_forwarded');
    assert.equal(forwarded.length, 1);
    assert.equal(forwarded[0]!.queue, 'notification');
    assert.equal(forwarded[0]!.busEventId, entry.busEventId);
    assert.equal(forwarded[0]!.eventId, '6b0f3b9e-6f1c-4b07-9f3e-0c7a1d1c2b3a');
    assert.equal(forwarded[0]!.detailType, 'ActivityLogged');
    assert.equal(forwarded[0]!.correlationId, 'corr-q');
    assert.equal(forwarded[0]!.attempt, 1);
    assert.ok(!JSON.stringify(logs).includes('never-logged-value'));
  });

  it('retries after 2 s and 4 s, then logs event_forward_failed with final: true', async () => {
    const sender = new FakeSender();
    sender.failuresLeft = 10;
    const { forwarder: f, clock } = forwarder(sender);
    f.forward(putEvents('teampulse.habit', 'HabitCreated').accepted![0]!);
    await f.idle();
    assert.equal(sender.sent.length, 1);
    assert.deepEqual(clock.pending, [2000]);

    clock.advance(2000);
    await f.idle();
    assert.equal(sender.sent.length, 2);
    assert.deepEqual(clock.pending, [4000]);

    clock.advance(4000);
    await f.idle();
    assert.equal(sender.sent.length, 3);
    assert.deepEqual(clock.pending, []);

    const failed = logs.filter((l) => l.eventName === 'event_forward_failed');
    assert.deepEqual(failed.map((l) => [l.attempt, l.final]), [[1, false], [2, false], [3, true]]);
    assert.ok(failed.every((l) => l.errorCode === 'NetworkingError' && l.queue === 'notification'));
    assert.equal(logs.filter((l) => l.eventName === 'event_forwarded').length, 0);
  });

  it('succeeds on a retry', async () => {
    const sender = new FakeSender();
    sender.failuresLeft = 1;
    const { forwarder: f, clock } = forwarder(sender);
    f.forward(putEvents('teampulse.habit', 'HabitCreated').accepted![0]!);
    await f.idle();
    clock.advance(2000);
    await f.idle();

    assert.equal(sender.sent.length, 2);
    const forwarded = logs.filter((l) => l.eventName === 'event_forwarded');
    assert.deepEqual(forwarded.map((l) => l.attempt), [2]);
  });

  it('does nothing for an entry without queues', async () => {
    const sender = new FakeSender();
    const { forwarder: f } = forwarder(sender);
    f.forward(putEvents('teampulse.tracking', 'StreakUpdated').accepted![0]!);
    await f.idle();
    assert.equal(sender.sent.length, 0);
  });
});
