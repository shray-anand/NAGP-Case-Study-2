// streak-processor: Event Tracking's Lambda that derives streaks from ActivityLogged
// (specs/004-event-pipeline-streaks, FR-012 to FR-018, research R6 and R7). It runs asynchronously,
// never in the member's request (constitution Principle IV), and touches only tracking-streaks and
// its own dead-letter queue (Principle II, D9).
//   1. Read the habit's day statuses and its streak item.
//   2. Apply the change if it is newer than the stored status for that day; otherwise it's stale.
//   3. Recompute, write the day and the streak, and publish StreakUpdated if a value changed.
// Repeats, the consumer outbox and dead-lettering come from the shared module.
import {
  createConsumer,
  type ConsumerDefinition,
  type ConsumerDependencies,
  type ConsumerHandler,
  type ProcessResult,
} from '@teampulse/lambda-shared';
import activityLoggedSchema from '../../../../contracts/events/activity-logged.schema.json' with { type: 'json' };
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import { computeStreak, isNewerChange, type DayEntry, type DayStatusValue } from './streak-rules.ts';
import { dateOfDay, dayStatusPut, readHabitState, streakPut } from './streak-store.ts';

export const FUNCTION_NAME = 'streak-processor';
const SOURCE = 'teampulse.tracking';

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

/** The consumer definition: what it accepts, what it publishes, and how it processes a change. */
export const streakProcessor: ConsumerDefinition<ActivityLoggedData> = {
  name: FUNCTION_NAME,
  accepts: [{ source: SOURCE, detailType: 'ActivityLogged', schemaVersion: 1, schema: activityLoggedSchema }],
  publishes: [{ source: SOURCE, detailType: 'StreakUpdated', schemaVersion: 1, schema: streakUpdatedSchema }],
  async process(event, ctx): Promise<ProcessResult> {
    const { userId, teamId, habitId, activityDate, status } = event.data;
    const state = await readHabitState(ctx.db, ctx.tableName, userId, habitId);

    const stored = state.days.find((d) => dateOfDay(d) === activityDate);
    if (stored && !isNewerChange(event, stored)) {
      // An older change for a day that already has a newer status (FR-014): nothing to do.
      return { writes: [], publish: [], outcome: 'stale' };
    }

    const days: DayEntry[] = state.days
      .filter((d) => dateOfDay(d) !== activityDate)
      .map((d) => ({ date: dateOfDay(d), status: d.status }));
    days.push({ date: activityDate, status });
    const values = computeStreak(days);

    const previous = state.streak
      ? { currentStreak: state.streak.currentStreak, longestStreak: state.streak.longestStreak }
      : { currentStreak: 0, longestStreak: 0 };
    const changed = values.currentStreak !== previous.currentStreak || values.longestStreak !== previous.longestStreak;

    const writes = [
      dayStatusPut(ctx.tableName, { userId, habitId, date: activityDate, status, changedAt: event.occurredAt, eventId: event.eventId }),
      streakPut(ctx.tableName, {
        userId,
        teamId,
        habitId,
        values,
        previousVersion: state.streak?.version,
        updatedAt: ctx.now().toISOString(),
      }),
    ];
    const data: StreakUpdatedData = {
      userId,
      teamId,
      habitId,
      currentStreak: values.currentStreak,
      longestStreak: values.longestStreak,
    };
    return {
      writes,
      publish: changed ? [{ source: SOURCE, detailType: 'StreakUpdated', schemaVersion: 1, data }] : [],
      outcome: 'applied',
    };
  },
};

/** A handler with replaced dependencies, for tests. */
export function createStreakProcessor(dependencies: ConsumerDependencies = {}): ConsumerHandler {
  return createConsumer(streakProcessor, dependencies);
}

/** The Lambda handler, as deployed and as the local dispatcher hosts it. */
export const handler: ConsumerHandler = createStreakProcessor();
