// In-memory fakes of the three AWS clients the consumer module uses (tasks T007). They implement
// only the commands the module sends, with the same names and response shapes.
import { randomUUID } from 'node:crypto';
import type { DynamoDBDocumentClient } from '@aws-sdk/lib-dynamodb';
import type { EventBridgeClient } from '@aws-sdk/client-eventbridge';
import type { SQSClient } from '@aws-sdk/client-sqs';

type Item = Record<string, unknown>;
type Command = { constructor: { name: string }; input: Record<string, unknown> };

const keyOf = (key: Item): string => `${String(key.pk)}|${String(key.sk)}`;
const clone = <T>(value: T): T => structuredClone(value);

/** A TransactionCanceledException shaped like the SDK's. */
export function transactionCanceled(reasons: Array<{ Code: string }>): Error {
  const error = new Error('Transaction cancelled') as Error & { CancellationReasons: Array<{ Code: string }> };
  error.name = 'TransactionCanceledException';
  error.CancellationReasons = reasons;
  return error;
}

/** A DynamoDB document client over a Map, supporting Get, Update and TransactWrite with Puts. */
export class FakeDocumentClient {
  readonly items = new Map<string, Item>();
  readonly commands: Command[] = [];
  /** Called before each TransactWrite is applied. Throw from it to simulate a cancellation. */
  beforeTransact: ((attempt: number) => void) | undefined;
  #transactions = 0;

  async send(command: Command): Promise<Record<string, unknown>> {
    this.commands.push(command);
    const input = command.input;
    switch (command.constructor.name) {
      case 'GetCommand': {
        const item = this.items.get(keyOf(input.Key as Item));
        return { Item: item === undefined ? undefined : clone(item) };
      }
      case 'UpdateCommand': {
        const key = keyOf(input.Key as Item);
        const item = this.items.get(key);
        if (!item) {
          throw Object.assign(new Error('The conditional request failed'), { name: 'ConditionalCheckFailedException' });
        }
        const values = input.ExpressionAttributeValues as Item;
        item.sentAt = values[':sentAt'];
        return {};
      }
      case 'TransactWriteCommand': {
        this.#transactions++;
        this.beforeTransact?.(this.#transactions);
        const writes = input.TransactItems as Array<{ Put?: { Item: Item; ConditionExpression?: string } }>;
        const reasons = writes.map((write) => {
          const put = write.Put;
          if (put?.ConditionExpression === 'attribute_not_exists(pk)' && this.items.has(keyOf(put.Item))) {
            return { Code: 'ConditionalCheckFailed' };
          }
          return { Code: 'None' };
        });
        if (reasons.some((r) => r.Code !== 'None')) {
          throw transactionCanceled(reasons);
        }
        for (const write of writes) {
          if (write.Put) {
            this.items.set(keyOf(write.Put.Item), clone(write.Put.Item));
          }
        }
        return {};
      }
      default:
        throw new Error(`FakeDocumentClient doesn't support ${command.constructor.name}`);
    }
  }

  get transactionCount(): number {
    return this.#transactions;
  }

  asClient(): DynamoDBDocumentClient {
    return this as unknown as DynamoDBDocumentClient;
  }
}

export interface PutEntry {
  EventBusName?: string;
  Source: string;
  DetailType: string;
  Detail: string;
}

/** An EventBridge client that records PutEvents entries. `failNext` makes the next calls fail. */
export class FakeEventBridge {
  readonly entries: PutEntry[] = [];
  failNext = 0;
  throwNext = 0;

  async send(command: Command): Promise<Record<string, unknown>> {
    if (command.constructor.name !== 'PutEventsCommand') {
      throw new Error(`FakeEventBridge doesn't support ${command.constructor.name}`);
    }
    if (this.throwNext > 0) {
      this.throwNext--;
      throw Object.assign(new Error('connect ECONNREFUSED'), { name: 'NetworkingError' });
    }
    const entries = command.input.Entries as PutEntry[];
    if (this.failNext > 0) {
      this.failNext--;
      return {
        FailedEntryCount: entries.length,
        Entries: entries.map(() => ({ ErrorCode: 'InternalFailure', ErrorMessage: 'injected' })),
      };
    }
    this.entries.push(...entries.map(clone));
    return { FailedEntryCount: 0, Entries: entries.map(() => ({ EventId: randomUUID() })) };
  }

  asClient(): EventBridgeClient {
    return this as unknown as EventBridgeClient;
  }
}

export interface SentMessage {
  QueueUrl: string;
  MessageBody: string;
  MessageAttributes: Record<string, { DataType: string; StringValue: string }>;
}

/** An SQS client that records SendMessage calls. */
export class FakeSqs {
  readonly messages: SentMessage[] = [];
  failNext = 0;

  async send(command: Command): Promise<Record<string, unknown>> {
    if (command.constructor.name !== 'SendMessageCommand') {
      throw new Error(`FakeSqs doesn't support ${command.constructor.name}`);
    }
    if (this.failNext > 0) {
      this.failNext--;
      throw Object.assign(new Error('connect ECONNREFUSED'), { name: 'NetworkingError' });
    }
    this.messages.push(clone(command.input) as unknown as SentMessage);
    return { MessageId: randomUUID() };
  }

  asClient(): SQSClient {
    return this as unknown as SQSClient;
  }
}
