// Integration harness: DynamoDB Local in a container (testcontainers), one table per test file,
// the real streak-processor handler with fake EventBridge and SQS clients
// (specs/004-event-pipeline-streaks tasks T020, research R14). Needs Docker: on this machine
// DOCKER_HOST=tcp://localhost:2375 (CLAUDE.md).
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { CreateTableCommand, DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { DynamoDBDocumentClient, GetCommand, QueryCommand } from '@aws-sdk/lib-dynamodb';
import { setLogSink, type ConsumerDependencies, type ConsumerHandler, type LogEntry } from '@teampulse/lambda-shared';
import { GenericContainer, type StartedTestContainer } from 'testcontainers';
import { FakeEventBridge, FakeSqs } from '../../shared/test/fakes.ts';
import { createStreakProcessor, type ActivityLoggedData, type StreakUpdatedData } from '../src/handler.ts';
import type { DayStatusItem, StreakItem } from '../src/streak-store.ts';

/** The DynamoDB Local image, kept equal to the one in compose.yaml. */
export const DYNAMODB_IMAGE = 'amazon/dynamodb-local:3.3.2';
const TABLES_FILE = new URL('../../../../infra/local/dynamodb/tables.json', import.meta.url);

export interface Dynamo {
  client: DynamoDBClient;
  db: DynamoDBDocumentClient;
  stop(): Promise<void>;
}

/** Starts DynamoDB Local in memory. */
export async function startDynamo(): Promise<Dynamo> {
  const container: StartedTestContainer = await new GenericContainer(DYNAMODB_IMAGE)
    .withCommand(['-jar', 'DynamoDBLocal.jar', '-inMemory', '-sharedDb'])
    .withExposedPorts(8000)
    .start();
  const client = new DynamoDBClient({
    region: 'us-east-1',
    endpoint: `http://${container.getHost()}:${container.getMappedPort(8000)}`,
    credentials: { accessKeyId: 'local', secretAccessKey: 'local' },
  });
  return {
    client,
    db: DynamoDBDocumentClient.from(client, { marshallOptions: { removeUndefinedValues: true } }),
    async stop() {
      client.destroy();
      await container.stop();
    },
  };
}

/** Creates a table with tracking-streaks' definition and a unique name. */
export async function createStreakTable(client: DynamoDBClient): Promise<string> {
  const { tables } = JSON.parse(readFileSync(TABLES_FILE, 'utf8')) as { tables: Array<Record<string, unknown>> };
  const { timeToLiveAttribute: _ttl, ...definition } = tables.find((t) => t.TableName === 'tracking-streaks') as Record<string, unknown>;
  const name = `tracking-streaks-${randomUUID().slice(0, 8)}`;
  await client.send(new CreateTableCommand({ ...(definition as object), TableName: name } as never));
  return name;
}

export interface Member {
  userId: string;
  teamId: string;
  habitId: string;
}

export function newMember(): Member {
  return { userId: randomUUID(), teamId: randomUUID(), habitId: randomUUID() };
}

export interface ChangeOptions {
  date: string;
  status: 'done' | 'missed';
  occurredAt?: string;
  eventId?: string;
  correlationId?: string;
  previousStatus?: 'done' | 'missed' | null;
}

let clock = Date.parse('2026-11-30T08:00:00.000Z');

/** A fresh, strictly increasing occurredAt. */
export function nextOccurredAt(): string {
  clock += 1000;
  return new Date(clock).toISOString();
}

/** An ActivityLogged as the bus delivers it to the Lambda. */
export function activityLogged(member: Member, change: ChangeOptions): Record<string, unknown> {
  const data: ActivityLoggedData = {
    activityId: randomUUID(),
    habitId: member.habitId,
    userId: member.userId,
    teamId: member.teamId,
    activityType: 'hydration',
    status: change.status,
    previousStatus: change.previousStatus ?? null,
    activityDate: change.date,
  };
  return {
    version: '0',
    id: randomUUID(),
    'detail-type': 'ActivityLogged',
    source: 'teampulse.tracking',
    account: '000000000000',
    time: new Date().toISOString(),
    region: 'us-east-1',
    resources: [],
    detail: {
      eventId: change.eventId ?? randomUUID(),
      schemaVersion: 1,
      occurredAt: change.occurredAt ?? nextOccurredAt(),
      correlationId: change.correlationId ?? 'it-correlation',
      traceparent: '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01',
      data,
    },
  };
}

/** The real handler over one table, with fake bus and queue, capturing logs. */
export class Processor {
  readonly bus = new FakeEventBridge();
  readonly sqs = new FakeSqs();
  readonly logs: LogEntry[] = [];
  readonly handler: ConsumerHandler;
  readonly dynamo: Dynamo;
  readonly table: string;

  constructor(dynamo: Dynamo, table: string, overrides: ConsumerDependencies = {}) {
    this.dynamo = dynamo;
    this.table = table;
    setLogSink((entry) => this.logs.push(entry));
    this.handler = createStreakProcessor({
      db: dynamo.db,
      events: this.bus.asClient(),
      sqs: this.sqs.asClient(),
      settings: { tableName: table, deadLetterQueueUrl: 'http://queue/streak-processor-dlq', eventBusName: 'teampulse' },
      conflictDelay: async () => new Promise((resolve) => setTimeout(resolve, 5 + Math.random() * 20)),
      ...overrides,
    });
  }

  /** Delivers one change and returns the event that was delivered. */
  async log(member: Member, change: ChangeOptions): Promise<Record<string, unknown>> {
    const event = activityLogged(member, change);
    await this.handler(event);
    return event;
  }

  async streak(member: Member): Promise<StreakItem | undefined> {
    const result = await this.dynamo.db.send(
      new GetCommand({ TableName: this.table, Key: { pk: `USER#${member.userId}`, sk: `STREAK#${member.habitId}` }, ConsistentRead: true }),
    );
    return result.Item as StreakItem | undefined;
  }

  async days(member: Member): Promise<DayStatusItem[]> {
    const result = await this.dynamo.db.send(
      new QueryCommand({
        TableName: this.table,
        KeyConditionExpression: 'pk = :pk AND begins_with(sk, :prefix)',
        ExpressionAttributeValues: { ':pk': `USER#${member.userId}`, ':prefix': `DAY#${member.habitId}#` },
        ConsistentRead: true,
      }),
    );
    return (result.Items ?? []) as DayStatusItem[];
  }

  async processedRecord(eventId: string): Promise<Record<string, unknown> | undefined> {
    const result = await this.dynamo.db.send(
      new GetCommand({ TableName: this.table, Key: { pk: `PROCESSED#streak-processor#${eventId}`, sk: 'PROCESSED' }, ConsistentRead: true }),
    );
    return result.Item;
  }

  /** The StreakUpdated events published so far for `member`, as envelopes. */
  published(member?: Member): Array<{ envelope: Record<string, unknown>; data: StreakUpdatedData }> {
    return this.bus.entries
      .map((e) => JSON.parse(e.Detail) as Record<string, unknown> & { data: StreakUpdatedData })
      .filter((envelope) => member === undefined || envelope.data.habitId === member.habitId)
      .map((envelope) => ({ envelope, data: envelope.data }));
  }

  logsNamed(name: string): LogEntry[] {
    return this.logs.filter((l) => l.eventName === name);
  }
}

/** `{ currentStreak, longestStreak }` of a Streak item, or undefined. */
export const values = (item: StreakItem | undefined) =>
  item === undefined ? undefined : { currentStreak: item.currentStreak, longestStreak: item.longestStreak };
