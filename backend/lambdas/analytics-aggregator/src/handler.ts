// analytics-aggregator: the Insight service's Lambda (specs/006-insights-manager-view, FR-001 to
// FR-008, FR-015 to FR-018, research R3 and R4). It runs asynchronously, never in a member's
// request (constitution Principle IV), writes only insight-user-daily and insight-team-daily, and
// publishes nothing.
//   - ActivityLogged: newer changes only. The habit's runs, its day status, the member's day counts
//     and the team's bucket, in one transaction.
//   - StreakUpdated: the habit's longest streak, newer updates only.
//   - HabitCompleted: the habit's completion day, once, and the member day's `completed`.
// Every write is guarded by the habit's `HabitRuns.version`; counts change only by ADD. Repeats,
// retries after a conflict and dead-lettering come from the shared module.
import {
  createConsumer,
  functionSettingName,
  requireSetting,
  type ConsumerDefinition,
  type ConsumerDependencies,
  type ConsumerHandler,
  type IncomingEvent,
  type ProcessContext,
  type ProcessResult,
  type TransactWrite,
} from '@teampulse/lambda-shared';
import activityLoggedSchema from '../../../../contracts/events/activity-logged.schema.json' with { type: 'json' };
import habitCompletedSchema from '../../../../contracts/events/habit-completed.schema.json' with { type: 'json' };
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import { deltas, isNewer, pruneRuns, setDay, utcDate, writeExpiresAt, type DayStatusValue } from './projection.ts';
import {
  dayStatusPut,
  getDayStatus,
  getHabitRuns,
  habitRunsPut,
  memberDayCompleted,
  memberDayCounts,
  runsSortKey,
  teamBucketCounts,
  userPartition,
  type HabitRunsItem,
} from './store.ts';

export const FUNCTION_NAME = 'analytics-aggregator';
const TRACKING = 'teampulse.tracking';
const HABIT = 'teampulse.habit';

/** The setting naming the team table (data-model.md section 13). */
export const TEAM_TABLE_SETTING = functionSettingName(FUNCTION_NAME, 'TEAM_TABLE_NAME');

/** `ActivityLogged` data (contracts/events/activity-logged.schema.json). */
export interface ActivityLoggedData {
  activityId: string;
  habitId: string;
  userId: string;
  teamId: string;
  activityType: string;
  status: DayStatusValue;
  previousStatus: DayStatusValue | null;
  activityDate: string;
}

/** `StreakUpdated` data (contracts/events/streak-updated.schema.json). */
export interface StreakUpdatedData {
  userId: string;
  teamId: string;
  habitId: string;
  currentStreak: number;
  longestStreak: number;
}

/** `HabitCompleted` data (contracts/events/habit-completed.schema.json). */
export interface HabitCompletedData {
  habitId: string;
  userId: string;
  teamId: string;
  activityType: string;
}

type IncomingData = ActivityLoggedData | StreakUpdatedData | HabitCompletedData;

/** Dependencies of the aggregator: the module's, plus the team table. */
export interface AggregatorDependencies extends ConsumerDependencies {
  /** The team table's name. Read from ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME on first use otherwise. */
  teamTableName?: string;
}

const empty = (outcome: 'stale' | 'unchanged'): ProcessResult => ({ writes: [], publish: [], outcome });
const applied = (writes: TransactWrite[]): ProcessResult => ({ writes, publish: [], outcome: 'applied' });

/** The runs item as stored, or a new one with no runs. */
function runsBase(stored: HabitRunsItem | undefined, userId: string, habitId: string): Omit<HabitRunsItem, 'version'> {
  if (stored) {
    const { version: _version, ...rest } = stored;
    return { ...rest, runs: stored.runs ?? [] };
  }
  return { pk: userPartition(userId), sk: runsSortKey(habitId), habitId, runs: [], updatedAt: '', expiresAt: 0 };
}

/** Stamps a runs item for a write at `now`, pruning runs older than 400 days (research R10). */
function stamped(item: Omit<HabitRunsItem, 'version'>, now: Date): Omit<HabitRunsItem, 'version'> {
  return { ...item, runs: pruneRuns(item.runs, utcDate(now)), updatedAt: now.toISOString(), expiresAt: writeExpiresAt(now) };
}

async function onActivityLogged(event: IncomingEvent<ActivityLoggedData>, ctx: ProcessContext, teamTable: string): Promise<ProcessResult> {
  const { userId, teamId, habitId, activityType, activityDate, status } = event.data;
  const runs = await getHabitRuns(ctx.db, ctx.tableName, userId, habitId);
  const stored = await getDayStatus(ctx.db, ctx.tableName, userId, habitId, activityDate);
  if (stored && !isNewer(event, stored)) {
    return empty('stale');
  }
  const now = ctx.now();
  const base = runsBase(runs, userId, habitId);
  const writes: TransactWrite[] = [
    habitRunsPut(
      ctx.tableName,
      stamped({ ...base, activityType: base.activityType ?? activityType, runs: setDay(base.runs, activityDate, status === 'done') }, now),
      runs?.version,
    ),
    dayStatusPut(ctx.tableName, { userId, habitId, date: activityDate, status, changedAt: event.occurredAt, eventId: event.eventId }),
  ];
  const delta = deltas(stored?.status, status);
  if (delta.done !== 0 || delta.missed !== 0) {
    writes.push(
      memberDayCounts(ctx.tableName, userId, activityDate, activityType, delta),
      teamBucketCounts(teamTable, { teamId, userId, date: activityDate, activityType, delta }),
    );
  }
  return applied(writes);
}

async function onStreakUpdated(event: IncomingEvent<StreakUpdatedData>, ctx: ProcessContext): Promise<ProcessResult> {
  const { userId, habitId, longestStreak } = event.data;
  const runs = await getHabitRuns(ctx.db, ctx.tableName, userId, habitId);
  if (runs?.streakChangedAt !== undefined && !isNewer(event, { changedAt: runs.streakChangedAt, eventId: runs.streakEventId ?? '' })) {
    return empty('stale');
  }
  const base = runsBase(runs, userId, habitId);
  return applied([
    habitRunsPut(
      ctx.tableName,
      stamped({ ...base, longestStreak, streakChangedAt: event.occurredAt, streakEventId: event.eventId }, ctx.now()),
      runs?.version,
    ),
  ]);
}

async function onHabitCompleted(event: IncomingEvent<HabitCompletedData>, ctx: ProcessContext): Promise<ProcessResult> {
  const { userId, habitId, activityType } = event.data;
  const runs = await getHabitRuns(ctx.db, ctx.tableName, userId, habitId);
  if (runs?.completedOn !== undefined) {
    return empty('unchanged');
  }
  const completedOn = utcDate(event.occurredAt);
  const base = runsBase(runs, userId, habitId);
  return applied([
    habitRunsPut(ctx.tableName, stamped({ ...base, activityType: base.activityType ?? activityType, completedOn }, ctx.now()), runs?.version),
    memberDayCompleted(ctx.tableName, userId, completedOn, activityType),
  ]);
}

/** The consumer definition, over the team table that `teamTable` names on first use. */
export function aggregatorDefinition(teamTable: () => string): ConsumerDefinition<IncomingData> {
  return {
    name: FUNCTION_NAME,
    accepts: [
      { source: TRACKING, detailType: 'ActivityLogged', schemaVersion: 1, schema: activityLoggedSchema },
      { source: TRACKING, detailType: 'StreakUpdated', schemaVersion: 1, schema: streakUpdatedSchema },
      { source: HABIT, detailType: 'HabitCompleted', schemaVersion: 1, schema: habitCompletedSchema },
    ],
    async process(event, ctx): Promise<ProcessResult> {
      switch (event.detailType) {
        case 'ActivityLogged':
          return onActivityLogged(event as IncomingEvent<ActivityLoggedData>, ctx, teamTable());
        case 'StreakUpdated':
          return onStreakUpdated(event as IncomingEvent<StreakUpdatedData>, ctx);
        case 'HabitCompleted':
          return onHabitCompleted(event as IncomingEvent<HabitCompletedData>, ctx);
        default:
          // The module's check accepts only the three kinds above.
          throw new Error(`Unexpected detail-type ${event.detailType}`);
      }
    },
  };
}

/**
 * A handler with replaced dependencies, for tests. The team table is read lazily, like the module's
 * own settings, so a host can set the environment after import; a missing one makes every event
 * reject, so the platform retries and then dead-letters it (research R18).
 */
export function createAnalyticsAggregator(dependencies: AggregatorDependencies = {}): ConsumerHandler {
  const { teamTableName, ...consumerDependencies } = dependencies;
  let teamTable = teamTableName;
  return createConsumer(
    aggregatorDefinition(() => (teamTable ??= requireSetting(process.env, TEAM_TABLE_SETTING))),
    consumerDependencies,
  );
}

/** The Lambda handler, as deployed and as the local dispatcher hosts it. */
export const handler: ConsumerHandler = createAnalyticsAggregator();
