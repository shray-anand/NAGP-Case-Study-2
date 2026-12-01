// GET /_local/dead-letters (specs/004-event-pipeline-streaks tasks T048,
// contracts/dispatcher-delivery.md).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import type { Message, ReceiveMessageCommand } from '@aws-sdk/client-sqs';
import { handleDeadLetters, type QueueReader } from '../src/dead-letters.ts';

const QUEUE = 'http://elasticmq:9324/000000000000/streak-processor-dlq';
const queues = new Map([['streak-processor', QUEUE]]);

function message(id: string, sentAt: number, detail: Record<string, unknown> | undefined, code = 'InvalidEvent'): Message {
  return {
    MessageId: id,
    Body: JSON.stringify({ version: '0', id: `bus-${id}`, 'detail-type': 'ActivityLogged', source: 'teampulse.tracking', detail }),
    Attributes: { SentTimestamp: String(sentAt) },
    MessageAttributes: {
      ErrorCode: { DataType: 'String', StringValue: code },
      ErrorMessage: { DataType: 'String', StringValue: `reason ${id}` },
      RequestID: { DataType: 'String', StringValue: `req-${id}` },
    },
  };
}

/** Returns the queue's messages in a rotating order, as SQS does, and records each call. */
class FakeQueue implements QueueReader {
  readonly calls: ReceiveMessageCommand[] = [];
  readonly messages: Message[];
  readonly fail: boolean;
  #turn = 0;

  constructor(messages: Message[], fail = false) {
    this.messages = messages;
    this.fail = fail;
  }

  async send(command: ReceiveMessageCommand): Promise<{ Messages?: Message[] }> {
    this.calls.push(command);
    if (this.fail) {
      throw new Error('ECONNREFUSED');
    }
    const start = this.#turn++ % Math.max(1, this.messages.length);
    const rotated = [...this.messages.slice(start), ...this.messages.slice(0, start)];
    return { Messages: rotated.slice(0, 10) };
  }
}

describe('GET /_local/dead-letters', () => {
  it('peeks without hiding or deleting, dedupes, and lists oldest first with every field', async () => {
    const queue = new FakeQueue([
      message('b', 2000, { eventId: 'e-b', correlationId: 'c-b' }),
      message('a', 1000, { eventId: 'e-a', correlationId: 'c-a' }, '200'),
      message('c', 3000, undefined),
    ]);
    const result = await handleDeadLetters(new URLSearchParams('function=streak-processor'), queues, queue);
    assert.equal(result.status, 200);
    const body = result.body as { function: string; count: number; messages: Array<Record<string, unknown>> };
    assert.equal(body.function, 'streak-processor');
    assert.equal(body.count, 3);
    assert.deepEqual(body.messages.map((m) => m.messageId), ['a', 'b', 'c']);
    assert.deepEqual(body.messages[0], {
      messageId: 'a',
      sentAt: new Date(1000).toISOString(),
      errorCode: '200',
      errorMessage: 'reason a',
      eventId: 'e-a',
      source: 'teampulse.tracking',
      detailType: 'ActivityLogged',
      correlationId: 'c-a',
      event: { version: '0', id: 'bus-a', 'detail-type': 'ActivityLogged', source: 'teampulse.tracking', detail: { eventId: 'e-a', correlationId: 'c-a' } },
    });
    assert.equal(body.messages[2]!.eventId, null);
    assert.equal(body.messages[2]!.correlationId, null);

    for (const call of queue.calls) {
      assert.equal(call.input.VisibilityTimeout, 0);
      assert.equal(call.input.QueueUrl, QUEUE);
      assert.equal(call.constructor.name, 'ReceiveMessageCommand');
    }
  });

  it('caps the listing at limit', async () => {
    const queue = new FakeQueue([1, 2, 3, 4].map((n) => message(`m${n}`, n, {})));
    const result = await handleDeadLetters(new URLSearchParams('function=streak-processor&limit=2'), queues, queue);
    assert.equal((result.body as { count: number }).count, 2);
  });

  it('returns an empty listing for an empty queue', async () => {
    const result = await handleDeadLetters(new URLSearchParams('function=streak-processor'), queues, new FakeQueue([]));
    assert.deepEqual(result.body, { function: 'streak-processor', count: 0, messages: [] });
  });

  for (const query of ['', 'function=', 'function=challenge-processor', 'function=streak-processor&limit=0', 'function=streak-processor&limit=101', 'function=streak-processor&limit=x']) {
    it(`answers 400 for "${query}"`, async () => {
      const result = await handleDeadLetters(new URLSearchParams(query), queues, new FakeQueue([]));
      assert.equal(result.status, 400);
    });
  }

  it('answers 503 when the queue can\'t be read', async () => {
    const result = await handleDeadLetters(new URLSearchParams('function=streak-processor'), queues, new FakeQueue([], true));
    assert.equal(result.status, 503);
  });
});
