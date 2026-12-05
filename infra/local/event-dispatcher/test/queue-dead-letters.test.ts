// GET /_local/dead-letters?queue=… (specs/007-notifications-reminders tasks T021,
// contracts/queue-delivery.md): the notification dead-letter queue beside the functions' queues.
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import type { Message, ReceiveMessageCommand } from '@aws-sdk/client-sqs';
import { handleDeadLetters, type QueueReader } from '../src/dead-letters.ts';

const FUNCTION_QUEUE = 'http://elasticmq:9324/000000000000/streak-processor-dlq';
const NOTIFICATION_DLQ = 'http://elasticmq:9324/000000000000/notification-dlq';
const functions = new Map([['streak-processor', FUNCTION_QUEUE]]);
const queues = new Map([['notification', NOTIFICATION_DLQ]]);

class FakeQueue implements QueueReader {
  readonly calls: ReceiveMessageCommand[] = [];
  readonly messages: Message[];

  constructor(messages: Message[]) {
    this.messages = messages;
  }

  async send(command: ReceiveMessageCommand): Promise<{ Messages?: Message[] }> {
    this.calls.push(command);
    return { Messages: this.messages };
  }
}

const redriven: Message = {
  MessageId: 'r-1',
  Body: JSON.stringify({ version: '0', id: 'bus-1', 'detail-type': 'StreakUpdated', source: 'teampulse.tracking', detail: { eventId: 'e-1', correlationId: 'c-1' } }),
  Attributes: { SentTimestamp: '1000' },
};

describe('GET /_local/dead-letters?queue=', () => {
  it('reads the notification dead-letter queue and names the queue', async () => {
    const reader = new FakeQueue([redriven]);
    const result = await handleDeadLetters(new URLSearchParams('queue=notification'), functions, reader, queues);
    assert.equal(result.status, 200);
    const body = result.body as Record<string, unknown> & { messages: Array<Record<string, unknown>> };
    assert.equal(Object.keys(body)[0], 'queue');
    assert.equal(body.queue, 'notification');
    assert.equal(body.count, 1);
    assert.equal(reader.calls[0]!.input.QueueUrl, NOTIFICATION_DLQ);
  });

  it('lists a message moved by redrive with a null errorCode and errorMessage', async () => {
    const result = await handleDeadLetters(new URLSearchParams('queue=notification'), functions, new FakeQueue([redriven]), queues);
    const message = (result.body as { messages: Array<Record<string, unknown>> }).messages[0]!;
    assert.equal(message.errorCode, null);
    assert.equal(message.errorMessage, null);
    assert.equal(message.eventId, 'e-1');
    assert.equal(message.detailType, 'StreakUpdated');
  });

  it('still lists a function queue under function', async () => {
    const result = await handleDeadLetters(new URLSearchParams('function=streak-processor'), functions, new FakeQueue([]), queues);
    assert.deepEqual(result.body, { function: 'streak-processor', count: 0, messages: [] });
  });

  for (const query of ['', 'queue=', 'queue=other', 'function=streak-processor&queue=notification', 'queue=notification&limit=0']) {
    it(`answers 400 for "${query}"`, async () => {
      const result = await handleDeadLetters(new URLSearchParams(query), functions, new FakeQueue([]), queues);
      assert.equal(result.status, 400);
    });
  }

  it('answers 400 for queue=notification when its URL is not set', async () => {
    const result = await handleDeadLetters(new URLSearchParams('queue=notification'), functions, new FakeQueue([]), new Map());
    assert.equal(result.status, 400);
  });
});
