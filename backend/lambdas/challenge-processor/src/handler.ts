// challenge-processor: the Challenge service's Lambda (specs/005-challenges-leaderboards-badges,
// FR-008 to FR-014, FR-022, FR-023, research R6). It runs asynchronously, never in a member's
// request (constitution Principle IV), and touches only challenge-progress and its own dead-letter
// queue (Principle II, D9). It never reads the Challenge database: each progress item keeps the
// enrollment copy from ChallengeJoined (D14).
//   - ActivityLogged: record the day status (newer changes only), recount every matching progress
//     item, update their team standings, award first-step and challenge-finisher.
//   - ChallengeJoined: create the progress item from the day statuses already kept (a join-day entry
//     logged before the join counts), add the member to the team standing, maybe award the finisher.
//   - StreakUpdated, HabitCompleted: award badges only.
// The member lock serialises a member's joins and logged days; versioned standings make concurrent
// members of one team re-run on fresh reads. Repeats, the consumer outbox and dead-lettering come
// from the shared module.
import {
  createConsumer,
  type ConsumerDefinition,
  type ConsumerDependencies,
  type ConsumerHandler,
  type IncomingEvent,
  type OutgoingEvent,
  type ProcessContext,
  type ProcessResult,
  type TransactWrite,
} from '@teampulse/lambda-shared';
import activityLoggedSchema from '../../../../contracts/events/activity-logged.schema.json' with { type: 'json' };
import badgeAwardedSchema from '../../../../contracts/events/badge-awarded.schema.json' with { type: 'json' };
import challengeJoinedSchema from '../../../../contracts/events/challenge-joined.schema.json' with { type: 'json' };
import challengeProgressUpdatedSchema from '../../../../contracts/events/challenge-progress-updated.schema.json' with { type: 'json' };
import habitCompletedSchema from '../../../../contracts/events/habit-completed.schema.json' with { type: 'json' };
import streakUpdatedSchema from '../../../../contracts/events/streak-updated.schema.json' with { type: 'json' };
import { CHALLENGE_FINISHER, FIRST_STEP, badgePut, newAwards, type BadgeTrigger } from './badges.ts';
import {
  countedDatesOf,
  dayPut,
  dayRecord,
  daySortKey,
  getStanding,
  lockPut,
  progressPut,
  progressSortKey,
  readBadges,
  readMemberState,
  standingPut,
  type MemberProgressItem,
} from './progress-store.ts';
import {
  applyMemberChange,
  countedDates,
  emptyStanding,
  inWindow,
  isNewerChange,
  memberPercent,
  reachedTargetOn,
  standingChanged,
  type DayStatusValue,
} from './scoring.ts';

export const FUNCTION_NAME = 'challenge-processor';
const CHALLENGE = 'teampulse.challenge';
const TRACKING = 'teampulse.tracking';
const HABIT = 'teampulse.habit';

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

/** `ChallengeJoined` data (contracts/events/challenge-joined.schema.json). */
export interface ChallengeJoinedData {
  challengeId: string;
  userId: string;
  teamId: string;
  activityType: string;
  startDate: string;
  endDate: string;
  target: number;
  joinedOn: string;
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

/** `ChallengeProgressUpdated` data (contracts/events/challenge-progress-updated.schema.json). */
export interface ChallengeProgressUpdatedData {
  challengeId: string;
  teamId: string;
  score: number;
  percentComplete: number;
  participants: number;
}

/** `BadgeAwarded` data (contracts/events/badge-awarded.schema.json). */
export interface BadgeAwardedData {
  userId: string;
  badgeId: string;
}

type IncomingData = ActivityLoggedData | ChallengeJoinedData | StreakUpdatedData | HabitCompletedData;

/** What one attempt writes, publishes and logs once committed. */
class Changes {
  readonly writes: TransactWrite[] = [];
  readonly publish: OutgoingEvent[] = [];
  readonly #afterCommit: Array<() => void> = [];

  standing(context: ProcessContext, data: ChallengeProgressUpdatedData): void {
    this.publish.push({ source: CHALLENGE, detailType: 'ChallengeProgressUpdated', schemaVersion: 1, data });
    this.#afterCommit.push(() =>
      context.logger.log('Information', 'Team standing updated', {
        eventName: 'standing_updated',
        challengeId: data.challengeId,
        teamId: data.teamId,
      }),
    );
  }

  award(context: ProcessContext, event: IncomingEvent, userId: string, badgeId: string, awardedOn: string): void {
    this.writes.push(
      badgePut(context.tableName, { userId, badgeId, awardedOn, eventId: event.eventId, awardedAt: context.now().toISOString() }),
    );
    const data: BadgeAwardedData = { userId, badgeId };
    this.publish.push({ source: CHALLENGE, detailType: 'BadgeAwarded', schemaVersion: 1, data });
    // The member is the entry's event context; the entry carries the badge slug only.
    this.#afterCommit.push(() => context.logger.log('Information', 'Badge awarded', { eventName: 'badge_awarded', badgeId }));
  }

  result(emptyOutcome: 'stale' | 'unchanged'): ProcessResult {
    if (this.writes.length === 0 && this.publish.length === 0) {
      return { writes: [], publish: [], outcome: emptyOutcome };
    }
    const after = [...this.#afterCommit];
    return { writes: this.writes, publish: this.publish, outcome: 'applied', committed: () => after.forEach((log) => log()) };
  }
}

/** The UTC date of an envelope's `occurredAt`. */
const utcDate = (occurredAt: string): string => new Date(occurredAt).toISOString().slice(0, 10);

async function onActivityLogged(event: IncomingEvent<ActivityLoggedData>, ctx: ProcessContext): Promise<ProcessResult> {
  const { userId, habitId, activityType, activityDate, status } = event.data;
  const state = await readMemberState(ctx.db, ctx.tableName, userId);
  const held = new Set(state.badges.map((b) => b.badgeId));
  const changes = new Changes();
  const now = ctx.now().toISOString();

  const sk = daySortKey(activityType, activityDate, habitId);
  const stored = state.days.find((d) => d.sk === sk);
  const current = !stored || isNewerChange(event, stored);
  let finisherOn: string | undefined;

  if (current) {
    changes.writes.push(
      lockPut(ctx.tableName, userId, state.lock?.version),
      dayPut(ctx.tableName, { userId, activityType, date: activityDate, habitId, status, changedAt: event.occurredAt, eventId: event.eventId }),
    );
    // Done means at least one habit of the type is done that day, as the statuses now stand (FR-008).
    const doneAfter =
      status === 'done' ||
      state.days
        .filter((d) => d.sk !== sk)
        .map(dayRecord)
        .some((d) => d.activityType === activityType && d.date === activityDate && d.status === 'done');

    for (const progress of state.progress) {
      if (progress.activityType !== activityType || !inWindow(activityDate, progress)) {
        continue;
      }
      const dates = new Set(countedDatesOf(progress));
      if (dates.has(activityDate) === doneAfter) {
        continue;
      }
      if (doneAfter) {
        dates.add(activityDate);
      } else {
        dates.delete(activityDate);
      }
      const counted = [...dates].sort();
      const reached = progress.reachedTargetOn ?? reachedTargetOn(counted, progress.target);
      if (progress.reachedTargetOn === undefined && reached !== undefined && (finisherOn === undefined || reached < finisherOn)) {
        finisherOn = reached;
      }
      changes.writes.push(
        progressPut(ctx.tableName, {
          ...progressFields(userId, progress),
          countedDates: counted,
          percentComplete: memberPercent(counted.length, progress.target),
          reachedTargetOn: reached,
          previousVersion: progress.version,
          updatedAt: now,
        }),
      );
      await updateStanding(ctx, changes, progress, progress.countedDays, counted.length, false, now);
    }
  }

  // First step: the member did mark a habit as done, even if a newer status replaced it already.
  if (status === 'done' && !held.has(FIRST_STEP)) {
    changes.award(ctx, event, userId, FIRST_STEP, activityDate);
  }
  if (finisherOn !== undefined && !held.has(CHALLENGE_FINISHER)) {
    changes.award(ctx, event, userId, CHALLENGE_FINISHER, finisherOn);
  }
  return changes.result(current ? 'unchanged' : 'stale');
}

async function onChallengeJoined(event: IncomingEvent<ChallengeJoinedData>, ctx: ProcessContext): Promise<ProcessResult> {
  const data = event.data;
  const state = await readMemberState(ctx.db, ctx.tableName, data.userId);
  const changes = new Changes();
  if (state.progress.some((p) => p.sk === progressSortKey(data.challengeId))) {
    return changes.result('unchanged');
  }
  const held = new Set(state.badges.map((b) => b.badgeId));
  const now = ctx.now().toISOString();

  // Every done day already kept inside the counting window counts, including the join date's
  // entry logged before the join (clarification Q2).
  const counted = countedDates(data, state.days.map(dayRecord));
  const reached = reachedTargetOn(counted, data.target);
  const progress: MemberProgressItem = {
    pk: '',
    sk: progressSortKey(data.challengeId),
    challengeId: data.challengeId,
    teamId: data.teamId,
    activityType: data.activityType,
    startDate: data.startDate,
    endDate: data.endDate,
    joinedOn: data.joinedOn,
    target: data.target,
    countedDays: 0,
    percentComplete: 0,
    version: 0,
    updatedAt: now,
  };
  changes.writes.push(
    lockPut(ctx.tableName, data.userId, state.lock?.version),
    progressPut(ctx.tableName, {
      ...progressFields(data.userId, progress),
      countedDates: counted,
      percentComplete: memberPercent(counted.length, data.target),
      reachedTargetOn: reached,
      previousVersion: undefined,
      updatedAt: now,
    }),
  );
  await updateStanding(ctx, changes, progress, 0, counted.length, true, now);
  if (reached !== undefined && !held.has(CHALLENGE_FINISHER)) {
    changes.award(ctx, event, data.userId, CHALLENGE_FINISHER, reached);
  }
  return changes.result('unchanged');
}

/** StreakUpdated and HabitCompleted only award badges, so they read only the member's badges and take no lock. */
async function onBadgeTrigger(
  event: IncomingEvent<StreakUpdatedData | HabitCompletedData>,
  trigger: BadgeTrigger,
  ctx: ProcessContext,
): Promise<ProcessResult> {
  const { userId } = event.data;
  const held = new Set((await readBadges(ctx.db, ctx.tableName, userId)).map((b) => b.badgeId));
  const changes = new Changes();
  for (const badgeId of newAwards(trigger, held)) {
    changes.award(ctx, event, userId, badgeId, utcDate(event.occurredAt));
  }
  return changes.result('unchanged');
}

function progressFields(userId: string, progress: MemberProgressItem) {
  return {
    userId,
    challengeId: progress.challengeId,
    teamId: progress.teamId,
    activityType: progress.activityType,
    startDate: progress.startDate,
    endDate: progress.endDate,
    joinedOn: progress.joinedOn,
    target: progress.target,
  };
}

/** Applies one member's change to their team's standing, and publishes it if a reported figure changed (FR-011). */
async function updateStanding(
  ctx: ProcessContext,
  changes: Changes,
  progress: MemberProgressItem,
  previous: number,
  next: number,
  joining: boolean,
  now: string,
): Promise<void> {
  const stored = await getStanding(ctx.db, ctx.tableName, progress.challengeId, progress.teamId);
  if (!stored && !joining) {
    // A join writes the progress item and the standing together, so this is never expected.
    throw new Error(`No team standing for a progress item (challenge ${progress.challengeId})`);
  }
  const before = stored ?? emptyStanding(progress.target);
  const after = applyMemberChange(before, previous, next, joining);
  changes.writes.push(
    standingPut(ctx.tableName, {
      challengeId: progress.challengeId,
      teamId: progress.teamId,
      values: after,
      previousVersion: stored?.version,
      updatedAt: now,
    }),
  );
  if (standingChanged(before, after)) {
    changes.standing(ctx, {
      challengeId: progress.challengeId,
      teamId: progress.teamId,
      score: after.score,
      percentComplete: after.percentComplete,
      participants: after.participants,
    });
  }
}

/** The consumer definition: what it accepts, what it publishes, and how it processes each event. */
export const challengeProcessor: ConsumerDefinition<IncomingData> = {
  name: FUNCTION_NAME,
  accepts: [
    { source: CHALLENGE, detailType: 'ChallengeJoined', schemaVersion: 1, schema: challengeJoinedSchema },
    { source: TRACKING, detailType: 'ActivityLogged', schemaVersion: 1, schema: activityLoggedSchema },
    { source: TRACKING, detailType: 'StreakUpdated', schemaVersion: 1, schema: streakUpdatedSchema },
    { source: HABIT, detailType: 'HabitCompleted', schemaVersion: 1, schema: habitCompletedSchema },
  ],
  publishes: [
    { source: CHALLENGE, detailType: 'ChallengeProgressUpdated', schemaVersion: 1, schema: challengeProgressUpdatedSchema },
    { source: CHALLENGE, detailType: 'BadgeAwarded', schemaVersion: 1, schema: badgeAwardedSchema },
  ],
  async process(event, ctx): Promise<ProcessResult> {
    switch (event.detailType) {
      case 'ActivityLogged':
        return onActivityLogged(event as IncomingEvent<ActivityLoggedData>, ctx);
      case 'ChallengeJoined':
        return onChallengeJoined(event as IncomingEvent<ChallengeJoinedData>, ctx);
      case 'StreakUpdated': {
        const streak = event as IncomingEvent<StreakUpdatedData>;
        return onBadgeTrigger(streak, { event: 'StreakUpdated', longestStreak: streak.data.longestStreak }, ctx);
      }
      case 'HabitCompleted':
        return onBadgeTrigger(event as IncomingEvent<HabitCompletedData>, { event: 'HabitCompleted' }, ctx);
      default:
        // The module's check accepts only the four kinds above.
        throw new Error(`Unexpected detail-type ${event.detailType}`);
    }
  },
};

/** A handler with replaced dependencies, for tests. */
export function createChallengeProcessor(dependencies: ConsumerDependencies = {}): ConsumerHandler {
  return createConsumer(challengeProcessor, dependencies);
}

/** The Lambda handler, as deployed and as the local dispatcher hosts it. */
export const handler: ConsumerHandler = createChallengeProcessor();
