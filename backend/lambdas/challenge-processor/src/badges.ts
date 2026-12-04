// The badge rules (backend/services/challenge/badge-rules/README.md, specs/005-challenges-leaderboards-badges
// data-model.md sections 8 and 11, research R8). The catalog is the shared badges.json; this module
// evaluates each rule kind and builds the award's put. A kind it doesn't know fails at import, and
// in the tests (tasks T066, T072).
import type { TransactWrite } from '@teampulse/lambda-shared';
import catalog from '../../../services/challenge/badge-rules/badges.json' with { type: 'json' };

/** The rule kinds this module evaluates. The badge-rules README lists the same four. */
export const KNOWN_RULE_KINDS = ['firstDoneDay', 'longestStreakAtLeast', 'habitCompleted', 'challengeTargetReached'] as const;

export type BadgeRule =
  | { kind: 'firstDoneDay' }
  | { kind: 'longestStreakAtLeast'; days: number }
  | { kind: 'habitCompleted' }
  | { kind: 'challengeTargetReached' };

/** A catalog badge as the processor needs it: its slug and rule. Names never leave the catalog. */
export interface Badge {
  id: string;
  rule: BadgeRule;
}

/** What happened to the member, as the rules see it (the badge-rules case format). */
export type BadgeTrigger =
  | { event: 'ActivityLogged'; status: 'done' | 'missed' }
  | { event: 'StreakUpdated'; longestStreak: number }
  | { event: 'HabitCompleted' }
  | { event: 'TargetReached' };

/** `BadgeAward` (data-model.md section 8). */
export interface BadgeAwardItem {
  pk: string;
  sk: string;
  badgeId: string;
  awardedOn: string;
  eventId: string;
  awardedAt: string;
}

function parseRule(id: string, rule: { kind: string; days?: number }): BadgeRule {
  switch (rule.kind) {
    case 'firstDoneDay':
    case 'habitCompleted':
    case 'challengeTargetReached':
      return { kind: rule.kind };
    case 'longestStreakAtLeast':
      if (typeof rule.days !== 'number' || !Number.isInteger(rule.days) || rule.days < 1) {
        throw new Error(`Badge ${id}: longestStreakAtLeast needs a positive whole number of days`);
      }
      return { kind: rule.kind, days: rule.days };
    default:
      throw new Error(`Badge ${id}: unknown rule kind ${rule.kind}`);
  }
}

/** The catalog, in display order. */
export const BADGES: readonly Badge[] = catalog.badges.map((b) => ({ id: b.id, rule: parseRule(b.id, b.rule) }));

/** The badge slugs the handler awards directly. */
export const FIRST_STEP = 'first-step';
export const CHALLENGE_FINISHER = 'challenge-finisher';
export const GOAL_ACHIEVED = 'goal-achieved';

/** `BadgeAward.sk` prefix. */
export const BADGE_PREFIX = 'BADGE#';

/** Whether `rule` holds for `trigger`. */
export function ruleHolds(rule: BadgeRule, trigger: BadgeTrigger): boolean {
  switch (rule.kind) {
    case 'firstDoneDay':
      return trigger.event === 'ActivityLogged' && trigger.status === 'done';
    case 'longestStreakAtLeast':
      return trigger.event === 'StreakUpdated' && trigger.longestStreak >= rule.days;
    case 'habitCompleted':
      return trigger.event === 'HabitCompleted';
    case 'challengeTargetReached':
      return trigger.event === 'TargetReached';
  }
}

/** The badges `trigger` newly awards a member who holds `held`, in catalog order (FR-023: at most once). */
export function newAwards(trigger: BadgeTrigger, held: ReadonlySet<string>): string[] {
  return BADGES.filter((b) => !held.has(b.id) && ruleHolds(b.rule, trigger)).map((b) => b.id);
}

/** The award's put, written only if the member doesn't hold the badge yet. Never updated or deleted. */
export function badgePut(
  tableName: string,
  input: { userId: string; badgeId: string; awardedOn: string; eventId: string; awardedAt: string },
): TransactWrite {
  const item: BadgeAwardItem = {
    pk: `USER#${input.userId}`,
    sk: `${BADGE_PREFIX}${input.badgeId}`,
    badgeId: input.badgeId,
    awardedOn: input.awardedOn,
    eventId: input.eventId,
    awardedAt: input.awardedAt,
  };
  return { Put: { TableName: tableName, Item: item, ConditionExpression: 'attribute_not_exists(pk)' } };
}
