// The API's types (FR-021), aliased from the types generated from contracts/openapi/*.yaml, and the
// query shapes the client takes.
import type { components } from './generated/identity';
import type { components as habitComponents } from './generated/habit';
import type { components as trackingComponents } from './generated/tracking';
import type { components as challengeComponents } from './generated/challenge';
import type { components as insightComponents } from './generated/insight';

export type Schemas = components['schemas'];
export type SessionResponse = Schemas['Session'];
export type Account = Schemas['Account'];
export type TeamRef = Schemas['TeamRef'];
export type TeamPage = Schemas['TeamPage'];
export type AdminTeam = Schemas['AdminTeam'];
export type AdminTeamPage = Schemas['AdminTeamPage'];
export type AdminUser = Schemas['AdminUser'];
export type AdminUserPage = Schemas['AdminUserPage'];
export type Role = Schemas['Role'];
export type AccountStatus = Schemas['AccountStatus'];

export type HabitSchemas = habitComponents['schemas'];
export type Habit = HabitSchemas['Habit'];
export type HabitPage = HabitSchemas['HabitPage'];
export type TeamHabit = HabitSchemas['TeamHabit'];
export type TeamHabitPage = HabitSchemas['TeamHabitPage'];
export type ActivityType = HabitSchemas['ActivityType'];
export type Visibility = HabitSchemas['Visibility'];
export type HabitStatus = HabitSchemas['HabitStatus'];

export type TrackingSchemas = trackingComponents['schemas'];
export type ActivityEntry = TrackingSchemas['ActivityEntry'];
export type ActivityEntryPage = TrackingSchemas['ActivityEntryPage'];
export type EntryStatus = TrackingSchemas['EntryStatus'];
export type Streak = TrackingSchemas['Streak'];
export type StreakPage = TrackingSchemas['StreakPage'];

export type ChallengeSchemas = challengeComponents['schemas'];
export type Challenge = ChallengeSchemas['Challenge'];
export type ChallengePage = ChallengeSchemas['ChallengePage'];
export type ChallengeStatus = ChallengeSchemas['ChallengeStatus'];
export type CreateChallengeRequest = ChallengeSchemas['CreateChallengeRequest'];
export type Enrollment = ChallengeSchemas['Enrollment'];
export type Progress = ChallengeSchemas['Progress'];
export type Leaderboard = ChallengeSchemas['Leaderboard'];
export type LeaderboardResults = ChallengeSchemas['LeaderboardResults'];
export type TeamStanding = ChallengeSchemas['TeamStanding'];
export type Badge = ChallengeSchemas['Badge'];
export type BadgeCollection = ChallengeSchemas['BadgeCollection'];

export type InsightSchemas = insightComponents['schemas'];
export type MemberAnalytics = InsightSchemas['MemberAnalytics'];
export type MemberFigure = InsightSchemas['MemberFigure'];
export type MemberDayFigure = InsightSchemas['MemberDayFigure'];
export type MemberActivityType = InsightSchemas['MemberActivityType'];
export type TeamAnalytics = InsightSchemas['TeamAnalytics'];
export type TeamFigure = InsightSchemas['TeamFigure'];
export type TeamDayFigure = InsightSchemas['TeamDayFigure'];
export type TeamActivityType = InsightSchemas['TeamActivityType'];

/** One query parameter's value. An array repeats the parameter, as `status` does on the habit list. */
export type QueryValue = string | number | readonly string[] | null | undefined;

/** How request() calls the API. */
export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE';
  body?: unknown;
  /** Send the session's token. Sign-in and registration don't. */
  auth?: boolean;
  /** Query parameters; empty values are left out. */
  query?: Record<string, QueryValue>;
}

/** A response's status with its parsed body. */
export interface Exchange<T> {
  status: number;
  body: T;
}

/** The admin user-list filters. */
export interface AdminUserQuery {
  teamId?: string;
  role?: string;
  status?: string;
  page?: number;
  pageSize?: number;
}

/** The habit-list filters the Habit API takes. Empty values are left out of the query. */
export interface HabitListQuery {
  q?: string;
  activityType?: ActivityType | '';
  status?: readonly HabitStatus[];
  page?: number;
  pageSize?: number;
}

/** The entry-list filters the Event Tracking API takes. Empty values are left out of the query. */
export interface EntryListQuery {
  habitId?: string;
  activityType?: ActivityType | '';
  status?: EntryStatus | '';
  from?: string;
  to?: string;
  page?: number;
  pageSize?: number;
}

/** The streak-list query. `today` is the member's local date, YYYY-MM-DD. */
export interface StreakListQuery {
  today: string;
  page?: number;
  pageSize?: number;
}

/** The challenge-list filters the Challenge API takes. `today` is the member's local date, YYYY-MM-DD. */
export interface ChallengeListQuery {
  today: string;
  status?: readonly ChallengeStatus[];
  activityType?: ActivityType | '';
  from?: string;
  to?: string;
  joined?: boolean;
  page?: number;
  pageSize?: number;
}

/** The outcome of a join: the enrollment, and whether this call created it (201) or it existed (200). */
export interface JoinResult {
  enrollment: Enrollment;
  created: boolean;
}

/** The range and filter of an analytics read. `today` is the member's local date, YYYY-MM-DD. */
export interface AnalyticsQuery {
  today: string;
  from: string;
  to: string;
  activityType?: ActivityType;
}
