// The API client (research R12): typed with the types generated from contracts/openapi/*.yaml,
// a bearer header from the session, the 401 rule from contracts/web-routes.md, and problem
// details parsed into ApiProblem. Identity, Habit, Event Tracking, Challenge and Insight share one request().
import { goto } from '$app/navigation';
import { session } from '#lib/session.svelte.ts';
import { signInUrl } from '#lib/return-to.ts';
import type { components } from './generated/identity';
import type { components as habitComponents } from './generated/habit';
import type { components as trackingComponents } from './generated/tracking';
import type { components as challengeComponents } from './generated/challenge';
import type { components as insightComponents } from './generated/insight';

export type Schemas = components['schemas'];
export type SessionResponse = Schemas['Session'];
export type Account = Schemas['Account'];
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

/** Shown for network failures and server errors, with the correlation ID for support. */
export const GENERIC_ERROR = 'Something went wrong. Try again.';

/** A failed API call. `detail` is safe to show; `fieldErrors` come from a 400 ValidationProblem. */
export class ApiProblem extends Error {
  readonly status: number;
  readonly detail: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly correlationId: string | null;

  constructor(status: number, detail: string, fieldErrors: Record<string, string[]> = {}, correlationId: string | null = null) {
    super(detail);
    this.name = 'ApiProblem';
    this.status = status;
    this.detail = detail;
    this.fieldErrors = fieldErrors;
    this.correlationId = correlationId;
  }

  /** Whether a service couldn't be reached in time and nothing was saved (503, FR-031): the user may retry. */
  get isUnavailable(): boolean {
    return this.status === 503;
  }

  /** The message to show: the detail, plus the correlation ID for unexpected failures. */
  get displayMessage(): string {
    return this.detail === GENERIC_ERROR && this.correlationId
      ? `${GENERIC_ERROR} (Reference: ${this.correlationId})`
      : this.detail;
  }
}

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'DELETE';
  body?: unknown;
  /** Send the session's token. Sign-in and registration don't. */
  auth?: boolean;
  /** Query parameters. An array repeats the parameter, as `status` does on the habit list. */
  query?: Record<string, string | number | readonly string[] | null | undefined>;
}

/** Calls the API and returns the parsed JSON body (undefined for 204), or throws ApiProblem. */
export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  return (await exchange<T>(path, options)).body;
}

/**
 * Calls the API and returns the status with the parsed JSON body, or throws ApiProblem. For
 * operations whose success codes differ in meaning, such as a join's 201 and 200.
 */
export async function exchange<T>(path: string, options: RequestOptions = {}): Promise<{ status: number; body: T }> {
  const { method = 'GET', body, auth = true, query } = options;
  const headers: Record<string, string> = { Accept: 'application/json' };
  const token = auth ? session.accessToken : null;
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  let response: Response;
  try {
    response = await fetch(withQuery(path, query), {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiProblem(0, GENERIC_ERROR);
  }

  if (response.ok) {
    const parsed = response.status === 204 ? undefined : ((await response.json()) as T);
    return { status: response.status, body: parsed as T };
  }

  // FR-035: a request that carried the session and got 401 means the session has ended.
  if (response.status === 401 && token) {
    session.signOut();
    await goto(signInUrl(new URL(window.location.href)), { replace: true });
  }

  throw await toProblem(response);
}

function withQuery(path: string, query: RequestOptions['query']): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (Array.isArray(value)) {
      for (const item of value) {
        params.append(key, item);
      }
    } else if (value !== null && value !== undefined && value !== '') {
      params.set(key, String(value));
    }
  }
  const search = params.toString();
  return search ? `${path}?${search}` : path;
}

async function toProblem(response: Response): Promise<ApiProblem> {
  const headerId = response.headers.get('x-correlation-id');
  if (response.status >= 500) {
    return new ApiProblem(response.status, GENERIC_ERROR, {}, headerId);
  }
  let problem: Record<string, unknown> = {};
  try {
    problem = (await response.json()) as Record<string, unknown>;
  } catch {
    // Not JSON: fall back to the generic message below.
  }
  const detail = typeof problem.detail === 'string' && problem.detail ? problem.detail : GENERIC_ERROR;
  const correlationId = typeof problem.correlationId === 'string' ? problem.correlationId : headerId;
  return new ApiProblem(response.status, detail, fieldErrors(problem.errors), correlationId);
}

function fieldErrors(errors: unknown): Record<string, string[]> {
  if (typeof errors !== 'object' || errors === null) {
    return {};
  }
  const result: Record<string, string[]> = {};
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages)) {
      result[field] = messages.filter((m): m is string => typeof m === 'string');
    }
  }
  return result;
}

const BASE = '/api/identity';

/** The nine Identity operations. */
export const identityApi = {
  signIn: (body: Schemas['SignInRequest']) =>
    request<SessionResponse>(`${BASE}/sessions`, { method: 'POST', body, auth: false }),
  register: (body: Schemas['RegistrationRequest']) =>
    request<SessionResponse>(`${BASE}/registrations`, { method: 'POST', body, auth: false }),
  me: () => request<Account>(`${BASE}/me`),
  listTeams: (page = 1, pageSize = 100) =>
    request<TeamPage>(`${BASE}/teams`, { auth: false, query: { page, pageSize } }),
  adminListTeams: (page = 1, pageSize = 20) =>
    request<AdminTeamPage>(`${BASE}/admin/teams`, { query: { page, pageSize } }),
  adminCreateTeam: (body: Schemas['CreateTeamRequest']) =>
    request<AdminTeam>(`${BASE}/admin/teams`, { method: 'POST', body }),
  adminListUsers: (filters: { teamId?: string; role?: string; status?: string; page?: number; pageSize?: number }) =>
    request<AdminUserPage>(`${BASE}/admin/users`, { query: filters }),
  adminSetRole: (userId: string, body: Schemas['SetRoleRequest']) =>
    request<AdminUser>(`${BASE}/admin/users/${encodeURIComponent(userId)}/role`, { method: 'PUT', body }),
  adminSetStatus: (userId: string, body: Schemas['SetStatusRequest']) =>
    request<AdminUser>(`${BASE}/admin/users/${encodeURIComponent(userId)}/status`, { method: 'PUT', body }),
};

/** The habit-list filters the Habit API takes. Empty values are left out of the query. */
export interface HabitListQuery {
  q?: string;
  activityType?: ActivityType | '';
  status?: readonly HabitStatus[];
  page?: number;
  pageSize?: number;
}

/** The six Habit operations (contracts/openapi/habit.yaml). */
export const habitApi = {
  listOwnHabits: (filters: HabitListQuery = {}) => request<HabitPage>('/api/habits', { query: { ...filters } }),
  createHabit: (body: HabitSchemas['CreateHabitRequest']) => request<Habit>('/api/habits', { method: 'POST', body }),
  listTeamHabits: (filters: Omit<HabitListQuery, 'status'> = {}) =>
    request<TeamHabitPage>('/api/habits/team', { query: { ...filters } }),
  getHabit: (habitId: string) => request<Habit>(`/api/habits/${encodeURIComponent(habitId)}`),
  updateHabit: (habitId: string, body: HabitSchemas['UpdateHabitRequest']) =>
    request<Habit>(`/api/habits/${encodeURIComponent(habitId)}`, { method: 'PUT', body }),
  setHabitStatus: (habitId: string, body: HabitSchemas['SetHabitStatusRequest']) =>
    request<Habit>(`/api/habits/${encodeURIComponent(habitId)}/status`, { method: 'PUT', body }),
};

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

/** The Event Tracking operations (contracts/openapi/tracking.yaml): entries and streaks. */
export const trackingApi = {
  logActivity: (habitId: string, activityDate: string, body: TrackingSchemas['LogActivityRequest']) =>
    request<ActivityEntry>(
      `/api/tracking/habits/${encodeURIComponent(habitId)}/entries/${encodeURIComponent(activityDate)}`,
      { method: 'PUT', body },
    ),
  listEntries: (filters: EntryListQuery = {}) =>
    request<ActivityEntryPage>('/api/tracking/entries', { query: { ...filters } }),
  /** One habit's streak for the caller. Zeros when there is no streak data (specs/004 FR-023). */
  getStreak: (habitId: string, today: string) =>
    request<Streak>(`/api/tracking/habits/${encodeURIComponent(habitId)}/streak`, { query: { today } }),
  /** One page of the caller's streaks. A habit that isn't listed has no streak yet. */
  listStreaks: (query: StreakListQuery) => request<StreakPage>('/api/tracking/streaks', { query: { ...query } }),
};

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

const CHALLENGES = '/api/challenges';
const challengePath = (challengeId: string) => `${CHALLENGES}/${encodeURIComponent(challengeId)}`;

/**
 * The eight Challenge operations (contracts/openapi/challenge.yaml, specs/005-challenges-leaderboards-badges
 * contracts/web-routes.md). Nothing here takes a user identifier: joined, progress and badges are the caller's.
 */
export const challengeApi = {
  list: ({ joined, ...query }: ChallengeListQuery) =>
    request<ChallengePage>(CHALLENGES, { query: { ...query, joined: joined === undefined ? undefined : String(joined) } }),
  /** Administrators only. `today` is the administrator's local date: the start can't be before it. */
  create: (body: CreateChallengeRequest, today: string) =>
    request<Challenge>(CHALLENGES, { method: 'POST', body, query: { today } }),
  get: (challengeId: string, today: string) => request<Challenge>(challengePath(challengeId), { query: { today } }),
  /** Administrators only. 409 once anyone has joined. */
  remove: (challengeId: string) => request<void>(challengePath(challengeId), { method: 'DELETE' }),
  /** Joins as a member of the caller's team. `created` is false when the caller had already joined (200). */
  join: async (challengeId: string, today: string) => {
    const { status, body } = await exchange<Enrollment>(`${challengePath(challengeId)}/enrollment`, {
      method: 'PUT',
      query: { today },
    });
    return { enrollment: body, created: status === 201 };
  },
  /** The caller's own progress. Zeros when not joined or not processed yet. */
  getProgress: (challengeId: string) => request<Progress>(`${challengePath(challengeId)}/progress`),
  getLeaderboard: (challengeId: string, today: string) =>
    request<Leaderboard>(`${challengePath(challengeId)}/leaderboard`, { query: { today } }),
  /** Every badge in display order, with the caller's earned dates. */
  getBadges: () => request<BadgeCollection>(`${CHALLENGES}/badges`),
};

/** The range and filter of an analytics read. `today` is the member's local date, YYYY-MM-DD. */
export interface AnalyticsQuery {
  today: string;
  from: string;
  to: string;
  activityType?: ActivityType;
}

/**
 * The two Insight operations (contracts/openapi/insight.yaml, specs/006-insights-manager-view
 * contracts/web-routes.md). Neither takes a user identifier: own analytics are the caller's, and a
 * team's are aggregates the service suppresses below 3 contributors.
 */
export const insightApi = {
  getMine: (query: AnalyticsQuery) => request<MemberAnalytics>('/api/insights/me', { query: { ...query } }),
  /** 403 for a team the caller may not read, the same for an unknown team. */
  getTeam: (teamId: string, query: AnalyticsQuery) =>
    request<TeamAnalytics>(`/api/insights/teams/${encodeURIComponent(teamId)}`, { query: { ...query } }),
};
