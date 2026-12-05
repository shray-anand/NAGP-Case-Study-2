// Integration harness: DynamoDB Local in a container (testcontainers), both Insight tables created
// from infra/local/dynamodb/tables.json under unique names, and the real analytics-aggregator handler
// with fake EventBridge and SQS clients (task T012, research R15). Needs Docker: on this machine
// DOCKER_HOST=tcp://localhost:2375 (CLAUDE.md). Every event it builds passes validateEvent.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { CreateTableCommand, DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { DynamoDBDocumentClient, GetCommand, QueryCommand, ScanCommand } from '@aws-sdk/lib-dynamodb';
import { setLogSink, validateEvent, type ConsumerHandler, type EventSchema, type LogEntry } from '@teampulse/lambda-shared';
import { GenericContainer, type StartedTestContainer } from 'testcontainers';
import activityLoggedSchema from '../../../../contracts/events/activity-logged.schema.json' with { type: 'json' };
import habitCompletedSchema from '../../../../contracts/events/habit-completed.schema.json' with { type: 'json' };
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import { FakeEventBridge, FakeSqs } from '../../shared/test/fakes.ts';
import {
  createAnalyticsAggregator,
  type ActivityLoggedData,
  type AggregatorDependencies,
  type HabitCompletedData,
  type StreakUpdatedData,
} from '../src/handler.ts';
import { addDays, type DayStatusValue } from '../src/projection.ts';
import type { HabitDayStatusItem, HabitRunsItem } from '../src/store.ts';

/** The DynamoDB Local image, kept equal to the one in compose.yaml. */
export const DYNAMODB_IMAGE = 'amazon/dynamodb-local:3.3.2';
const TABLES_FILE = new URL('../../../../infra/local/dynamodb/tables.json', import.meta.url);
export const TRACEPARENT = '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01';
export const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736';
export const DEAD_LETTER_QUEUE_URL = 'http://queue/analytics-aggregator-dlq';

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

/** Creates a table with the definition of `name` in tables.json, under a unique name. */
async function createTable(client: DynamoDBClient, name: string): Promise<string> {
  const { tables } = JSON.parse(readFileSync(TABLES_FILE, 'utf8')) as { tables: Array<Record<string, unknown>> };
  const { timeToLiveAttribute: _ttl, ...definition } = tables.find((t) => t.TableName === name) as Record<string, unknown>;
  const unique = `${name}-${randomUUID().slice(0, 8)}`;
  await client.send(new CreateTableCommand({ ...(definition as object), TableName: unique } as never));
  return unique;
}

export interface Tables {
  user: string;
  team: string;
}

/** Creates insight-user-daily and insight-team-daily, both under unique names. */
export async function createTables(client: DynamoDBClient): Promise<Tables> {
  return { user: await createTable(client, 'insight-user-daily'), team: await createTable(client, 'insight-team-daily') };
}

/** The real UTC date plus `offset` days, `YYYY-MM-DD`. */
export function day(offset: number): string {
  return addDays(new Date().toISOString().slice(0, 10), offset);
}

export interface Member {
  userId: string;
  teamId: string;
  habitId: string;
}

export function newMember(teamId: string = randomUUID()): Member {
  return { userId: randomUUID(), teamId, habitId: randomUUID() };
}

let clock = Date.now() - 60 * 60 * 1000;

/** A fresh, strictly increasing occurredAt. */
export function nextOccurredAt(): string {
  clock += 1000;
  return new Date(clock).toISOString();
}

export interface EnvelopeOptions {
  eventId?: string;
  occurredAt?: string;
  correlationId?: string;
}

const SCHEMAS: Record<string, EventSchema> = {
  ActivityLogged: activityLoggedSchema,
  StreakUpdated: streakUpdatedSchema,
  HabitCompleted: habitCompletedSchema,
};

/** An event as the bus delivers it to the Lambda, checked against its contract. */
export function busEvent(source: string, detailType: string, data: unknown, options: EnvelopeOptions = {}): Record<string, unknown> {
  const detail = {
    eventId: options.eventId ?? randomUUID(),
    schemaVersion: 1,
    occurredAt: options.occurredAt ?? nextOccurredAt(),
    correlationId: options.correlationId ?? 'it-correlation',
    traceparent: TRACEPARENT,
    data,
  };
  const schema = SCHEMAS[detailType];
  if (schema) {
    const problems = validateEvent(source, detailType, detail, schema);
    if (problems.length > 0) {
      throw new Error(`${detailType} breaks its contract: ${problems.join('; ')}`);
    }
  }
  return {
    version: '0',
    id: randomUUID(),
    'detail-type': detailType,
    source,
    account: '000000000000',
    time: new Date().toISOString(),
    region: 'us-east-1',
    resources: [],
    detail,
  };
}

export interface LogOptions extends EnvelopeOptions {
  date: string;
  status: DayStatusValue;
  habitId?: string;
  activityType?: string;
}

export function activityLogged(member: Member, change: LogOptions): Record<string, unknown> {
  const data: ActivityLoggedData = {
    activityId: randomUUID(),
    habitId: change.habitId ?? member.habitId,
    userId: member.userId,
    teamId: member.teamId,
    activityType: change.activityType ?? 'exercise',
    status: change.status,
    previousStatus: null,
    activityDate: change.date,
  };
  return busEvent('teampulse.tracking', 'ActivityLogged', data, change);
}

export function streakUpdated(
  member: Member,
  longestStreak: number,
  options: EnvelopeOptions & { habitId?: string } = {},
): Record<string, unknown> {
  const data: StreakUpdatedData = {
    userId: member.userId,
    teamId: member.teamId,
    habitId: options.habitId ?? member.habitId,
    currentStreak: Math.min(1, longestStreak),
    longestStreak,
  };
  return busEvent('teampulse.tracking', 'StreakUpdated', data, options);
}

export function habitCompleted(
  member: Member,
  options: EnvelopeOptions & { habitId?: string; activityType?: string } = {},
): Record<string, unknown> {
  const data: HabitCompletedData = {
    habitId: options.habitId ?? member.habitId,
    userId: member.userId,
    teamId: member.teamId,
    activityType: options.activityType ?? 'exercise',
  };
  return busEvent('teampulse.habit', 'HabitCompleted', data, options);
}

export const eventIdOf = (event: Record<string, unknown>): string => (event.detail as { eventId: string }).eventId;
export const occurredAtOf = (event: Record<string, unknown>): string => (event.detail as { occurredAt: string }).occurredAt;

/** A member day's figures, absent attributes as 0. */
export interface DayFigures {
  done: number;
  missed: number;
  completed: number;
}

/** A team bucket's figures. */
export interface BucketFigures {
  done: number;
  missed: number;
  contributors: string[];
}

/** The real handler over two tables, with fake bus and queue, capturing logs. */
export class Aggregator {
  readonly bus = new FakeEventBridge();
  readonly sqs = new FakeSqs();
  readonly logs: LogEntry[] = [];
  readonly handler: ConsumerHandler;
  readonly dynamo: Dynamo;
  readonly tables: Tables;

  constructor(dynamo: Dynamo, tables: Tables, overrides: AggregatorDependencies = {}) {
    this.dynamo = dynamo;
    this.tables = tables;
    setLogSink((entry) => this.logs.push(entry));
    this.handler = createAnalyticsAggregator({
      db: dynamo.db,
      events: this.bus.asClient(),
      sqs: this.sqs.asClient(),
      settings: { tableName: tables.user, deadLetterQueueUrl: DEAD_LETTER_QUEUE_URL, eventBusName: 'teampulse' },
      teamTableName: tables.team,
      conflictDelay: async () => new Promise((resolve) => setTimeout(resolve, 5 + Math.random() * 20)),
      ...overrides,
    });
  }

  /** Delivers an event as the platform would: a rejection after a lost race is retried, up to `attempts`. */
  async deliver(event: Record<string, unknown>, attempts = 10): Promise<void> {
    for (let attempt = 1; ; attempt++) {
      try {
        await this.handler(event);
        return;
      } catch (error) {
        if (attempt >= attempts || !(error instanceof Error) || error.name !== 'TransactionCanceledException') {
          throw error;
        }
        await new Promise((resolve) => setTimeout(resolve, 10 * attempt + Math.random() * 20));
      }
    }
  }

  async log(member: Member, change: LogOptions): Promise<Record<string, unknown>> {
    const event = activityLogged(member, change);
    await this.deliver(event);
    return event;
  }

  private async get<T>(table: string, pk: string, sk: string): Promise<T | undefined> {
    const result = await this.dynamo.db.send(new GetCommand({ TableName: table, Key: { pk, sk }, ConsistentRead: true }));
    return result.Item as T | undefined;
  }

  runs(member: Member, habitId: string = member.habitId): Promise<HabitRunsItem | undefined> {
    return this.get(this.tables.user, `USER#${member.userId}`, `RUNS#${habitId}`);
  }

  status(member: Member, date: string, habitId: string = member.habitId): Promise<HabitDayStatusItem | undefined> {
    return this.get(this.tables.user, `USER#${member.userId}`, `STATUS#${habitId}#${date}`);
  }

  memberDayItem(member: Member, date: string, activityType = 'exercise'): Promise<Record<string, unknown> | undefined> {
    return this.get(this.tables.user, `USER#${member.userId}`, `DAY#${date}#${activityType}`);
  }

  async memberDay(member: Member, date: string, activityType = 'exercise'): Promise<DayFigures | undefined> {
    const item = await this.memberDayItem(member, date, activityType);
    return item === undefined
      ? undefined
      : { done: Number(item.done ?? 0), missed: Number(item.missed ?? 0), completed: Number(item.completed ?? 0) };
  }

  bucketItem(teamId: string, date: string, activityType = 'exercise'): Promise<Record<string, unknown> | undefined> {
    return this.get(this.tables.team, `TEAM#${teamId}`, `DAY#${date}#${activityType}`);
  }

  async bucket(teamId: string, date: string, activityType = 'exercise'): Promise<BucketFigures | undefined> {
    const item = await this.bucketItem(teamId, date, activityType);
    return item === undefined
      ? undefined
      : {
          done: Number(item.done ?? 0),
          missed: Number(item.missed ?? 0),
          contributors: [...((item.contributors as Set<string> | undefined) ?? [])].sort(),
        };
  }

  processedRecord(eventId: string): Promise<Record<string, unknown> | undefined> {
    return this.get(this.tables.user, `PROCESSED#analytics-aggregator#${eventId}`, 'PROCESSED');
  }

  async partition(member: Member, prefix = ''): Promise<Array<Record<string, unknown>>> {
    const result = await this.dynamo.db.send(
      new QueryCommand({
        TableName: this.tables.user,
        KeyConditionExpression: prefix === '' ? 'pk = :pk' : 'pk = :pk AND begins_with(sk, :prefix)',
        ExpressionAttributeValues: prefix === '' ? { ':pk': `USER#${member.userId}` } : { ':pk': `USER#${member.userId}`, ':prefix': prefix },
        ConsistentRead: true,
      }),
    );
    return result.Items ?? [];
  }

  private async scan(table: string): Promise<Array<Record<string, unknown>>> {
    const items: Array<Record<string, unknown>> = [];
    let startKey: Record<string, unknown> | undefined;
    do {
      const page = await this.dynamo.db.send(new ScanCommand({ TableName: table, ConsistentRead: true, ExclusiveStartKey: startKey }));
      items.push(...(page.Items ?? []));
      startKey = page.LastEvaluatedKey;
    } while (startKey);
    return items.sort((a, b) => `${String(a.pk)}|${String(a.sk)}`.localeCompare(`${String(b.pk)}|${String(b.sk)}`));
  }

  /** Every item in both tables, for "nothing changed" checks. */
  async allItems(): Promise<{ user: Array<Record<string, unknown>>; team: Array<Record<string, unknown>> }> {
    return { user: await this.scan(this.tables.user), team: await this.scan(this.tables.team) };
  }

  logsNamed(name: string): LogEntry[] {
    return this.logs.filter((l) => l.eventName === name);
  }

  logsFor(event: Record<string, unknown>): LogEntry[] {
    const eventId = eventIdOf(event);
    return this.logs.filter((l) => l.eventId === eventId);
  }

  /** The outcome of the event's last `event_processed` entry. */
  outcomeOf(event: Record<string, unknown>): unknown {
    return this.logsFor(event)
      .filter((l) => l.eventName === 'event_processed')
      .at(-1)?.outcome;
  }
}

/** `HabitRuns.expiresAt` bounds for a write made between `before` and now. */
export function writeExpiryRange(before: number): [number, number] {
  const days = 400 * 24 * 60 * 60;
  return [Math.floor(before / 1000) + days, Math.floor(Date.now() / 1000) + days];
}
