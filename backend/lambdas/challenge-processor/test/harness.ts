// Integration harness: DynamoDB Local in a container (testcontainers), one table per test file
// created from infra/local/dynamodb/tables.json's challenge-progress entry, and the real
// challenge-processor handler with fake EventBridge and SQS clients (tasks T045 to T047, T067,
// research R16). Needs Docker: on this machine DOCKER_HOST=tcp://localhost:2375 (CLAUDE.md).
// Dates are relative to the real UTC date, so day statuses never look expired.
import { randomUUID } from 'node:crypto';
import { readFileSync } from 'node:fs';
import { CreateTableCommand, DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { DynamoDBDocumentClient, GetCommand, QueryCommand, ScanCommand } from '@aws-sdk/lib-dynamodb';
import { setLogSink, validateEvent, type ConsumerDependencies, type ConsumerHandler, type LogEntry } from '@teampulse/lambda-shared';
import { GenericContainer, type StartedTestContainer } from 'testcontainers';
import badgeAwardedSchema from '../../../../contracts/events/badge-awarded.schema.json' with { type: 'json' };
import progressUpdatedSchema from '../../../../contracts/events/challenge-progress-updated.schema.json' with { type: 'json' };
import { FakeEventBridge, FakeSqs } from '../../shared/test/fakes.ts';
import type { BadgeAwardItem } from '../src/badges.ts';
import {
  createChallengeProcessor,
  type ActivityLoggedData,
  type BadgeAwardedData,
  type ChallengeJoinedData,
  type ChallengeProgressUpdatedData,
} from '../src/handler.ts';
import type { DayStatusItem, MemberLockItem, MemberProgressItem, TeamStandingItem } from '../src/progress-store.ts';
import { addDays } from '../src/scoring.ts';

/** The DynamoDB Local image, kept equal to the one in compose.yaml. */
export const DYNAMODB_IMAGE = 'amazon/dynamodb-local:3.3.2';
const TABLES_FILE = new URL('../../../../infra/local/dynamodb/tables.json', import.meta.url);
export const TRACEPARENT = '00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01';
export const TRACE_ID = '4bf92f3577b34da6a3ce929d0e0e4736';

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

/** Creates a table with challenge-progress's definition and a unique name. */
export async function createProgressTable(client: DynamoDBClient): Promise<string> {
  const { tables } = JSON.parse(readFileSync(TABLES_FILE, 'utf8')) as { tables: Array<Record<string, unknown>> };
  const { timeToLiveAttribute: _ttl, ...definition } = tables.find((t) => t.TableName === 'challenge-progress') as Record<string, unknown>;
  const name = `challenge-progress-${randomUUID().slice(0, 8)}`;
  await client.send(new CreateTableCommand({ ...(definition as object), TableName: name } as never));
  return name;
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

export interface Challenge {
  challengeId: string;
  activityType: string;
  startDate: string;
  endDate: string;
  target: number;
}

export function newChallenge(overrides: Partial<Challenge> = {}): Challenge {
  return { challengeId: randomUUID(), activityType: 'exercise', startDate: day(-5), endDate: day(20), target: 3, ...overrides };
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
  schemaVersion?: number;
}

/** An event as the bus delivers it to the Lambda. */
export function busEvent(source: string, detailType: string, data: unknown, options: EnvelopeOptions = {}): Record<string, unknown> {
  return {
    version: '0',
    id: randomUUID(),
    'detail-type': detailType,
    source,
    account: '000000000000',
    time: new Date().toISOString(),
    region: 'us-east-1',
    resources: [],
    detail: {
      eventId: options.eventId ?? randomUUID(),
      schemaVersion: options.schemaVersion ?? 1,
      occurredAt: options.occurredAt ?? nextOccurredAt(),
      correlationId: options.correlationId ?? 'it-correlation',
      traceparent: TRACEPARENT,
      data,
    },
  };
}

export interface LogOptions extends EnvelopeOptions {
  date: string;
  status: 'done' | 'missed';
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

export function challengeJoined(member: Member, challenge: Challenge, joinedOn: string = day(0), options: EnvelopeOptions = {}): Record<string, unknown> {
  const data: ChallengeJoinedData = {
    challengeId: challenge.challengeId,
    userId: member.userId,
    teamId: member.teamId,
    activityType: challenge.activityType,
    startDate: challenge.startDate,
    endDate: challenge.endDate,
    target: challenge.target,
    joinedOn,
  };
  return busEvent('teampulse.challenge', 'ChallengeJoined', data, options);
}

export function streakUpdated(member: Member, longestStreak: number, options: EnvelopeOptions = {}): Record<string, unknown> {
  return busEvent(
    'teampulse.tracking',
    'StreakUpdated',
    { userId: member.userId, teamId: member.teamId, habitId: member.habitId, currentStreak: longestStreak, longestStreak },
    options,
  );
}

export function habitCompleted(member: Member, options: EnvelopeOptions = {}): Record<string, unknown> {
  return busEvent(
    'teampulse.habit',
    'HabitCompleted',
    { habitId: member.habitId, userId: member.userId, teamId: member.teamId, activityType: 'exercise' },
    options,
  );
}

export const eventIdOf = (event: Record<string, unknown>): string => (event.detail as { eventId: string }).eventId;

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
    this.handler = createChallengeProcessor({
      db: dynamo.db,
      events: this.bus.asClient(),
      sqs: this.sqs.asClient(),
      settings: { tableName: table, deadLetterQueueUrl: 'http://queue/challenge-processor-dlq', eventBusName: 'teampulse' },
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

  async join(member: Member, challenge: Challenge, joinedOn: string = day(0)): Promise<Record<string, unknown>> {
    const event = challengeJoined(member, challenge, joinedOn);
    await this.deliver(event);
    return event;
  }

  async log(member: Member, change: LogOptions): Promise<Record<string, unknown>> {
    const event = activityLogged(member, change);
    await this.deliver(event);
    return event;
  }

  private async get<T>(pk: string, sk: string): Promise<T | undefined> {
    const result = await this.dynamo.db.send(new GetCommand({ TableName: this.table, Key: { pk, sk }, ConsistentRead: true }));
    return result.Item as T | undefined;
  }

  progress(member: Member, challenge: Challenge): Promise<MemberProgressItem | undefined> {
    return this.get(`USER#${member.userId}`, `PROGRESS#${challenge.challengeId}`);
  }

  standing(challenge: Challenge, teamId: string): Promise<TeamStandingItem | undefined> {
    return this.get(`CHALLENGE#${challenge.challengeId}`, `TEAM#${teamId}`);
  }

  lock(member: Member): Promise<MemberLockItem | undefined> {
    return this.get(`USER#${member.userId}`, 'MEMBER');
  }

  processedRecord(eventId: string): Promise<Record<string, unknown> | undefined> {
    return this.get(`PROCESSED#challenge-processor#${eventId}`, 'PROCESSED');
  }

  async partition(member: Member, prefix = ''): Promise<Array<Record<string, unknown>>> {
    const result = await this.dynamo.db.send(
      new QueryCommand({
        TableName: this.table,
        KeyConditionExpression: prefix === '' ? 'pk = :pk' : 'pk = :pk AND begins_with(sk, :prefix)',
        ExpressionAttributeValues: prefix === '' ? { ':pk': `USER#${member.userId}` } : { ':pk': `USER#${member.userId}`, ':prefix': prefix },
        ConsistentRead: true,
      }),
    );
    return result.Items ?? [];
  }

  async days(member: Member): Promise<DayStatusItem[]> {
    return (await this.partition(member, 'DAY#')) as unknown as DayStatusItem[];
  }

  async badges(member: Member): Promise<BadgeAwardItem[]> {
    return (await this.partition(member, 'BADGE#')) as unknown as BadgeAwardItem[];
  }

  async badgeIds(member: Member): Promise<string[]> {
    return (await this.badges(member)).map((b) => b.badgeId).sort();
  }

  /** Every item in the table, for "nothing changed" checks. */
  async allItems(): Promise<Array<Record<string, unknown>>> {
    const items: Array<Record<string, unknown>> = [];
    let startKey: Record<string, unknown> | undefined;
    do {
      const page = await this.dynamo.db.send(new ScanCommand({ TableName: this.table, ConsistentRead: true, ExclusiveStartKey: startKey }));
      items.push(...(page.Items ?? []));
      startKey = page.LastEvaluatedKey;
    } while (startKey);
    return items.sort((a, b) => `${String(a.pk)}|${String(a.sk)}`.localeCompare(`${String(b.pk)}|${String(b.sk)}`));
  }

  /** The published ChallengeProgressUpdated envelopes, each checked against its contract. */
  progressUpdates(challenge?: Challenge): Array<{ envelope: Record<string, unknown>; data: ChallengeProgressUpdatedData }> {
    return this.bus.entries
      .filter((e) => e.DetailType === 'ChallengeProgressUpdated')
      .map((e) => {
        const envelope = JSON.parse(e.Detail) as Record<string, unknown> & { data: ChallengeProgressUpdatedData };
        const problems = validateEvent(e.Source, e.DetailType, envelope, progressUpdatedSchema);
        if (problems.length > 0) {
          throw new Error(`ChallengeProgressUpdated breaks its contract: ${problems.join('; ')}`);
        }
        return { envelope, data: envelope.data };
      })
      .filter((p) => challenge === undefined || p.data.challengeId === challenge.challengeId);
  }

  /** The published BadgeAwarded envelopes, each checked against its contract. */
  badgeAwards(member?: Member): Array<{ envelope: Record<string, unknown>; data: BadgeAwardedData }> {
    return this.bus.entries
      .filter((e) => e.DetailType === 'BadgeAwarded')
      .map((e) => {
        const envelope = JSON.parse(e.Detail) as Record<string, unknown> & { data: BadgeAwardedData };
        const problems = validateEvent(e.Source, e.DetailType, envelope, badgeAwardedSchema);
        if (problems.length > 0) {
          throw new Error(`BadgeAwarded breaks its contract: ${problems.join('; ')}`);
        }
        return { envelope, data: envelope.data };
      })
      .filter((p) => member === undefined || p.data.userId === member.userId);
  }

  logsNamed(name: string): LogEntry[] {
    return this.logs.filter((l) => l.eventName === name);
  }

  logsFor(event: Record<string, unknown>): LogEntry[] {
    const eventId = eventIdOf(event);
    return this.logs.filter((l) => l.eventId === eventId);
  }
}

/** The figures of a standing item, or undefined. */
export const figures = (item: TeamStandingItem | undefined) =>
  item === undefined
    ? undefined
    : { participants: item.participants, score: item.score, cappedDays: item.cappedDays, percentComplete: item.percentComplete };

/** A progress item's counted days, sorted. */
export const counted = (item: MemberProgressItem | undefined): string[] => [...(item?.countedDates ?? [])].sort();
