// The aggregator's items in insight-user-daily and insight-team-daily (specs/006-insights-manager-view
// data-model.md sections 1 to 5, research R3 and R4). Reads are consistent GetItem calls, HabitRuns
// first: every change to a habit bumps `HabitRuns.version` in the same transaction, so a change
// committed after that read fails the version condition and the module processes the event again.
// Counts change only by ADD, so concurrent changes of different habits add up.
import { GetCommand, type DynamoDBDocumentClient } from '@aws-sdk/lib-dynamodb';
import type { TransactWrite } from '@teampulse/lambda-shared';
import { dateExpiresAt, type DayStatusValue, type Deltas } from './projection.ts';

/** `pk` of every member item. */
export const userPartition = (userId: string): string => `USER#${userId}`;
/** `TeamBucket.pk`. */
export const teamPartition = (teamId: string): string => `TEAM#${teamId}`;
/** `HabitRuns.sk`. */
export const runsSortKey = (habitId: string): string => `RUNS#${habitId}`;
/** `HabitDayStatus.sk`. */
export const statusSortKey = (habitId: string, date: string): string => `STATUS#${habitId}#${date}`;
/** `MemberDay.sk` and `TeamBucket.sk`. */
export const daySortKey = (date: string, activityType: string): string => `DAY#${date}#${activityType}`;

/** `HabitRuns` (section 1). */
export interface HabitRunsItem {
  pk: string;
  sk: string;
  habitId: string;
  activityType?: string;
  runs: string[];
  longestStreak?: number;
  streakChangedAt?: string;
  streakEventId?: string;
  completedOn?: string;
  version: number;
  updatedAt: string;
  expiresAt: number;
}

/** `HabitDayStatus` (section 2). */
export interface HabitDayStatusItem {
  pk: string;
  sk: string;
  status: DayStatusValue;
  changedAt: string;
  eventId: string;
  expiresAt: number;
}

async function getItem<T>(db: DynamoDBDocumentClient, tableName: string, pk: string, sk: string): Promise<T | undefined> {
  const result = await db.send(new GetCommand({ TableName: tableName, Key: { pk, sk }, ConsistentRead: true }));
  return result.Item as T | undefined;
}

/** Reads a habit's runs item. Read it before anything it guards. */
export function getHabitRuns(db: DynamoDBDocumentClient, tableName: string, userId: string, habitId: string): Promise<HabitRunsItem | undefined> {
  return getItem(db, tableName, userPartition(userId), runsSortKey(habitId));
}

/** Reads a habit's stored status for one day. */
export function getDayStatus(
  db: DynamoDBDocumentClient,
  tableName: string,
  userId: string,
  habitId: string,
  date: string,
): Promise<HabitDayStatusItem | undefined> {
  return getItem(db, tableName, userPartition(userId), statusSortKey(habitId, date));
}

/**
 * The versioned put of a habit's runs item: `version` is the read one + 1, and the condition is on
 * the version read, or `attribute_not_exists(pk)` for the first write.
 */
export function habitRunsPut(tableName: string, item: Omit<HabitRunsItem, 'version'>, previousVersion: number | undefined): TransactWrite {
  const stored: HabitRunsItem = { ...item, version: (previousVersion ?? 0) + 1 };
  return {
    Put: {
      TableName: tableName,
      Item: stored,
      ...(previousVersion === undefined
        ? { ConditionExpression: 'attribute_not_exists(pk)' }
        : { ConditionExpression: 'version = :version', ExpressionAttributeValues: { ':version': previousVersion } }),
    },
  } as TransactWrite;
}

/** The day status's put. The habit's runs item guards it. */
export function dayStatusPut(
  tableName: string,
  input: { userId: string; habitId: string; date: string; status: DayStatusValue; changedAt: string; eventId: string },
): TransactWrite {
  const item: HabitDayStatusItem = {
    pk: userPartition(input.userId),
    sk: statusSortKey(input.habitId, input.date),
    status: input.status,
    changedAt: input.changedAt,
    eventId: input.eventId,
    expiresAt: dateExpiresAt(input.date),
  };
  return { Put: { TableName: tableName, Item: item } } as TransactWrite;
}

/** `MemberDay` (section 3): ADD the deltas to `done` and `missed`. */
export function memberDayCounts(tableName: string, userId: string, date: string, activityType: string, delta: Deltas): TransactWrite {
  return {
    Update: {
      TableName: tableName,
      Key: { pk: userPartition(userId), sk: daySortKey(date, activityType) },
      UpdateExpression: 'ADD done :done, missed :missed SET #date = :date, activityType = :activityType, expiresAt = :expiresAt',
      ExpressionAttributeNames: { '#date': 'date' },
      ExpressionAttributeValues: {
        ':done': delta.done,
        ':missed': delta.missed,
        ':date': date,
        ':activityType': activityType,
        ':expiresAt': dateExpiresAt(date),
      },
    },
  } as TransactWrite;
}

/** `MemberDay` (section 3): ADD 1 to `completed`. */
export function memberDayCompleted(tableName: string, userId: string, date: string, activityType: string): TransactWrite {
  return {
    Update: {
      TableName: tableName,
      Key: { pk: userPartition(userId), sk: daySortKey(date, activityType) },
      UpdateExpression: 'ADD completed :one SET #date = :date, activityType = :activityType, expiresAt = :expiresAt',
      ExpressionAttributeNames: { '#date': 'date' },
      ExpressionAttributeValues: { ':one': 1, ':date': date, ':activityType': activityType, ':expiresAt': dateExpiresAt(date) },
    },
  } as TransactWrite;
}

/** `TeamBucket` (section 5): ADD the deltas, and the member to `contributors`. */
export function teamBucketCounts(
  tableName: string,
  input: { teamId: string; userId: string; date: string; activityType: string; delta: Deltas },
): TransactWrite {
  return {
    Update: {
      TableName: tableName,
      Key: { pk: teamPartition(input.teamId), sk: daySortKey(input.date, input.activityType) },
      UpdateExpression:
        'ADD done :done, missed :missed, contributors :member SET teamId = :teamId, #date = :date, activityType = :activityType, expiresAt = :expiresAt',
      ExpressionAttributeNames: { '#date': 'date' },
      ExpressionAttributeValues: {
        ':done': input.delta.done,
        ':missed': input.delta.missed,
        ':member': new Set([input.userId]),
        ':teamId': input.teamId,
        ':date': input.date,
        ':activityType': input.activityType,
        ':expiresAt': dateExpiresAt(input.date),
      },
    },
  } as TransactWrite;
}
