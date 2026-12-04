// The streak store, tracking-streaks (specs/004-event-pipeline-streaks data-model.md sections 1
// and 2, research R6). The processor reads a habit's day statuses and its streak item, and writes
// both back in the consumer module's transaction. Every Streak write carries `version` + 1 and a
// condition on the version it read, so two events for one habit can't both win on a stale read.
import { GetCommand, QueryCommand, type DynamoDBDocumentClient } from '@aws-sdk/lib-dynamodb';
import type { TransactWrite } from '@teampulse/lambda-shared';
import type { DayStatusValue, StreakValues } from './streak-rules.ts';

/** `DayStatus` (data-model.md section 2). */
export interface DayStatusItem {
  pk: string;
  sk: string;
  status: DayStatusValue;
  changedAt: string;
  eventId: string;
}

/** `Streak` (data-model.md section 1). `latestDoneDate` is absent when there is no done day. */
export interface StreakItem {
  pk: string;
  sk: string;
  userId: string;
  teamId: string;
  habitId: string;
  currentStreak: number;
  longestStreak: number;
  latestDoneDate?: string;
  version: number;
  updatedAt: string;
}

/** `Streak.pk` and `DayStatus.pk`: the owner's partition. */
export const userPartition = (userId: string): string => `USER#${userId}`;
/** `Streak.sk`. */
export const streakSortKey = (habitId: string): string => `STREAK#${habitId}`;
/** The prefix of every `DayStatus.sk` of one habit. */
export const dayPrefix = (habitId: string): string => `DAY#${habitId}#`;
/** `DayStatus.sk`. */
export const daySortKey = (habitId: string, date: string): string => `${dayPrefix(habitId)}${date}`;

/** The date in a `DayStatus.sk`. */
export const dateOfDay = (item: DayStatusItem): string => item.sk.slice(item.sk.lastIndexOf('#') + 1);

export interface HabitState {
  days: DayStatusItem[];
  streak: StreakItem | undefined;
}

/** Reads the habit's streak item, then every day status of the habit, with consistent reads. */
export async function readHabitState(
  db: DynamoDBDocumentClient,
  tableName: string,
  userId: string,
  habitId: string,
): Promise<HabitState> {
  // The streak first: every day change bumps its version in the same transaction, so a day committed
  // after this read fails the streak's condition and the attempt re-runs. Reading the days first let a
  // change land between the two reads and pass the condition with days that missed it (read skew,
  // specs/005-challenges-leaderboards-badges research R19).
  const streak = await db.send(
    new GetCommand({
      TableName: tableName,
      Key: { pk: userPartition(userId), sk: streakSortKey(habitId) },
      ConsistentRead: true,
    }),
  );

  const days: DayStatusItem[] = [];
  let startKey: Record<string, unknown> | undefined;
  do {
    const page = await db.send(
      new QueryCommand({
        TableName: tableName,
        KeyConditionExpression: 'pk = :pk AND begins_with(sk, :prefix)',
        ExpressionAttributeValues: { ':pk': userPartition(userId), ':prefix': dayPrefix(habitId) },
        ConsistentRead: true,
        ExclusiveStartKey: startKey,
      }),
    );
    days.push(...((page.Items ?? []) as DayStatusItem[]));
    startKey = page.LastEvaluatedKey;
  } while (startKey);
  return { days, streak: streak.Item as StreakItem | undefined };
}

/** The DayStatus put (data-model.md section 2). The Streak put's condition guards it. */
export function dayStatusPut(
  tableName: string,
  input: { userId: string; habitId: string; date: string; status: DayStatusValue; changedAt: string; eventId: string },
): TransactWrite {
  const item: DayStatusItem = {
    pk: userPartition(input.userId),
    sk: daySortKey(input.habitId, input.date),
    status: input.status,
    changedAt: input.changedAt,
    eventId: input.eventId,
  };
  return { Put: { TableName: tableName, Item: item } };
}

/** The Streak put (data-model.md section 1), conditioned on the version read. */
export function streakPut(
  tableName: string,
  input: {
    userId: string;
    teamId: string;
    habitId: string;
    values: StreakValues;
    previousVersion: number | undefined;
    updatedAt: string;
  },
): TransactWrite {
  const item: StreakItem = {
    pk: userPartition(input.userId),
    sk: streakSortKey(input.habitId),
    userId: input.userId,
    teamId: input.teamId,
    habitId: input.habitId,
    currentStreak: input.values.currentStreak,
    longestStreak: input.values.longestStreak,
    ...(input.values.latestDoneDate === null ? {} : { latestDoneDate: input.values.latestDoneDate }),
    version: (input.previousVersion ?? 0) + 1,
    updatedAt: input.updatedAt,
  };
  return {
    Put: {
      TableName: tableName,
      Item: item,
      ...(input.previousVersion === undefined
        ? { ConditionExpression: 'attribute_not_exists(pk)' }
        : { ConditionExpression: 'version = :version', ExpressionAttributeValues: { ':version': input.previousVersion } }),
    },
  };
}
