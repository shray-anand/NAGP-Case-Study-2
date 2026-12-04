// The progress store, challenge-progress (specs/005-challenges-leaderboards-badges data-model.md
// sections 4 to 8, research R5 and R6). The processor reads a member's whole partition (lock, day
// statuses, progress items and badges) with one consistent Query, reads team standings by key, and
// writes everything back in the consumer module's transaction. Every versioned put carries
// `version` + 1 and a condition on the version read, or `attribute_not_exists(pk)` for the first, so
// a concurrent change cancels the transaction and the module processes the event again.
import { GetCommand, QueryCommand, type DynamoDBDocumentClient } from '@aws-sdk/lib-dynamodb';
import type { TransactWrite } from '@teampulse/lambda-shared';
import { BADGE_PREFIX, type BadgeAwardItem } from './badges.ts';
import { dayNumber, type DayRecord, type DayStatusValue, type StandingValues } from './scoring.ts';

/** How long a day status is kept after its date (research R7). */
export const DAY_STATUS_RETENTION_DAYS = 10;

/** `MemberLock.sk`. */
export const LOCK_SORT_KEY = 'MEMBER';
const DAY_PREFIX = 'DAY#';
const PROGRESS_PREFIX = 'PROGRESS#';

/** `pk` of every member item. */
export const userPartition = (userId: string): string => `USER#${userId}`;
/** `DayStatus.sk`. */
export const daySortKey = (activityType: string, date: string, habitId: string): string =>
  `${DAY_PREFIX}${activityType}#${date}#${habitId}`;
/** `MemberProgress.sk`. */
export const progressSortKey = (challengeId: string): string => `${PROGRESS_PREFIX}${challengeId}`;
/** `TeamStanding.pk`. */
export const challengePartition = (challengeId: string): string => `CHALLENGE#${challengeId}`;
/** `TeamStanding.sk`. */
export const teamSortKey = (teamId: string): string => `TEAM#${teamId}`;

/** `MemberLock` (section 4). */
export interface MemberLockItem {
  pk: string;
  sk: string;
  version: number;
}

/** `DayStatus` (section 5). */
export interface DayStatusItem {
  pk: string;
  sk: string;
  status: DayStatusValue;
  changedAt: string;
  eventId: string;
  expiresAt: number;
}

/** `MemberProgress` (section 6). `countedDates` is absent when empty: DynamoDB has no empty sets. */
export interface MemberProgressItem {
  pk: string;
  sk: string;
  challengeId: string;
  teamId: string;
  activityType: string;
  startDate: string;
  endDate: string;
  joinedOn: string;
  target: number;
  countedDates?: Set<string>;
  countedDays: number;
  percentComplete: number;
  reachedTargetOn?: string;
  version: number;
  updatedAt: string;
}

/** `TeamStanding` (section 7). */
export interface TeamStandingItem extends StandingValues {
  pk: string;
  sk: string;
  challengeId: string;
  teamId: string;
  version: number;
  updatedAt: string;
}

/** Everything in a member's partition the processor uses. */
export interface MemberState {
  lock: MemberLockItem | undefined;
  days: DayStatusItem[];
  progress: MemberProgressItem[];
  badges: BadgeAwardItem[];
}

/** The parts of a `DayStatus.sk`. Activity types and dates hold no `#`; the habit ID is last. */
export function dayRecord(item: DayStatusItem): DayRecord {
  const [, activityType = '', date = '', habitId = ''] = item.sk.split('#');
  return { activityType, date, habitId, status: item.status };
}

/** A progress item's counted days, sorted. */
export function countedDatesOf(item: MemberProgressItem): string[] {
  return [...(item.countedDates ?? [])].sort();
}

async function queryAll(
  db: DynamoDBDocumentClient,
  tableName: string,
  pk: string,
  prefix: string | undefined,
): Promise<Array<Record<string, unknown>>> {
  const items: Array<Record<string, unknown>> = [];
  let startKey: Record<string, unknown> | undefined;
  do {
    const page = await db.send(
      new QueryCommand({
        TableName: tableName,
        KeyConditionExpression: prefix === undefined ? 'pk = :pk' : 'pk = :pk AND begins_with(sk, :prefix)',
        ExpressionAttributeValues: prefix === undefined ? { ':pk': pk } : { ':pk': pk, ':prefix': prefix },
        ConsistentRead: true,
        ExclusiveStartKey: startKey,
      }),
    );
    items.push(...(page.Items ?? []));
    startKey = page.LastEvaluatedKey;
  } while (startKey);
  return items;
}

/**
 * Reads the member's whole partition (research R6). The lock is read first, on its own: every
 * change to the member's days or progress bumps it in the same transaction, so a change committed
 * after this read fails the lock's condition and the attempt re-runs on fresh reads. Reading it
 * inside the Query would put it after the `DAY#` items in key order, and a change committed between
 * the two would pass the condition with days that miss it (read skew; research R19).
 */
export async function readMemberState(db: DynamoDBDocumentClient, tableName: string, userId: string): Promise<MemberState> {
  const lock = await db.send(
    new GetCommand({ TableName: tableName, Key: { pk: userPartition(userId), sk: LOCK_SORT_KEY }, ConsistentRead: true }),
  );
  const state: MemberState = { lock: lock.Item as MemberLockItem | undefined, days: [], progress: [], badges: [] };
  for (const item of await queryAll(db, tableName, userPartition(userId), undefined)) {
    const sk = String(item.sk);
    if (sk === LOCK_SORT_KEY) {
      // Already read above, before the rest; the Query's copy may be newer and must not replace it.
      continue;
    } else if (sk.startsWith(DAY_PREFIX)) {
      state.days.push(item as unknown as DayStatusItem);
    } else if (sk.startsWith(PROGRESS_PREFIX)) {
      state.progress.push(item as unknown as MemberProgressItem);
    } else if (sk.startsWith(BADGE_PREFIX)) {
      state.badges.push(item as unknown as BadgeAwardItem);
    }
  }
  return state;
}

/** Reads only the member's badges, for events that can do nothing but award one. */
export async function readBadges(db: DynamoDBDocumentClient, tableName: string, userId: string): Promise<BadgeAwardItem[]> {
  return (await queryAll(db, tableName, userPartition(userId), BADGE_PREFIX)) as unknown as BadgeAwardItem[];
}

/** Reads one team standing with a consistent read. */
export async function getStanding(
  db: DynamoDBDocumentClient,
  tableName: string,
  challengeId: string,
  teamId: string,
): Promise<TeamStandingItem | undefined> {
  const result = await db.send(
    new GetCommand({
      TableName: tableName,
      Key: { pk: challengePartition(challengeId), sk: teamSortKey(teamId) },
      ConsistentRead: true,
    }),
  );
  return result.Item as TeamStandingItem | undefined;
}

/** The condition of a versioned put: on the version read, or that the item doesn't exist yet. */
function versionCondition(previousVersion: number | undefined): Partial<NonNullable<TransactWrite['Put']>> {
  return previousVersion === undefined
    ? { ConditionExpression: 'attribute_not_exists(pk)' }
    : { ConditionExpression: 'version = :version', ExpressionAttributeValues: { ':version': previousVersion } };
}

function versionedPut(tableName: string, item: Record<string, unknown>, previousVersion: number | undefined): TransactWrite {
  return { Put: { TableName: tableName, Item: item, ...versionCondition(previousVersion) } } as TransactWrite;
}

/** The member lock's put (section 4): serialises the member's joins and logged days (research R6). */
export function lockPut(tableName: string, userId: string, previousVersion: number | undefined): TransactWrite {
  const item: MemberLockItem = { pk: userPartition(userId), sk: LOCK_SORT_KEY, version: (previousVersion ?? 0) + 1 };
  return versionedPut(tableName, item as unknown as Record<string, unknown>, previousVersion);
}

/** `DayStatus.expiresAt`: epoch seconds of `date` + 10 days, 00:00 UTC (research R7). */
export function dayExpiresAt(date: string): number {
  return (dayNumber(date) + DAY_STATUS_RETENTION_DAYS) * 24 * 60 * 60;
}

/** The day status's put. The member lock's condition guards it. */
export function dayPut(
  tableName: string,
  input: { userId: string; activityType: string; date: string; habitId: string; status: DayStatusValue; changedAt: string; eventId: string },
): TransactWrite {
  const item: DayStatusItem = {
    pk: userPartition(input.userId),
    sk: daySortKey(input.activityType, input.date, input.habitId),
    status: input.status,
    changedAt: input.changedAt,
    eventId: input.eventId,
    expiresAt: dayExpiresAt(input.date),
  };
  return { Put: { TableName: tableName, Item: item } };
}

/** The member progress put (section 6), versioned. */
export function progressPut(
  tableName: string,
  input: {
    userId: string;
    challengeId: string;
    teamId: string;
    activityType: string;
    startDate: string;
    endDate: string;
    joinedOn: string;
    target: number;
    countedDates: readonly string[];
    percentComplete: number;
    reachedTargetOn: string | undefined;
    previousVersion: number | undefined;
    updatedAt: string;
  },
): TransactWrite {
  const item: Record<string, unknown> = {
    pk: userPartition(input.userId),
    sk: progressSortKey(input.challengeId),
    challengeId: input.challengeId,
    teamId: input.teamId,
    activityType: input.activityType,
    startDate: input.startDate,
    endDate: input.endDate,
    joinedOn: input.joinedOn,
    target: input.target,
    countedDays: input.countedDates.length,
    percentComplete: input.percentComplete,
    version: (input.previousVersion ?? 0) + 1,
    updatedAt: input.updatedAt,
  };
  if (input.countedDates.length > 0) {
    item.countedDates = new Set(input.countedDates);
  }
  if (input.reachedTargetOn !== undefined) {
    item.reachedTargetOn = input.reachedTargetOn;
  }
  return versionedPut(tableName, item, input.previousVersion);
}

/** The team standing put (section 7), versioned: members of one team conflict here and re-run (research R14). */
export function standingPut(
  tableName: string,
  input: { challengeId: string; teamId: string; values: StandingValues; previousVersion: number | undefined; updatedAt: string },
): TransactWrite {
  const item: TeamStandingItem = {
    pk: challengePartition(input.challengeId),
    sk: teamSortKey(input.teamId),
    challengeId: input.challengeId,
    teamId: input.teamId,
    target: input.values.target,
    participants: input.values.participants,
    score: input.values.score,
    cappedDays: input.values.cappedDays,
    percentComplete: input.values.percentComplete,
    version: (input.previousVersion ?? 0) + 1,
    updatedAt: input.updatedAt,
  };
  return versionedPut(tableName, item as unknown as Record<string, unknown>, input.previousVersion);
}
