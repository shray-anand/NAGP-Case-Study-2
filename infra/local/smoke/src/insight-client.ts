// Insight calls through the gateway (contracts/openapi/insight.yaml), shared by the insights checks
// (specs/006-insights-manager-view tasks T028, T051). Every call returns its status, its body and the
// X-Correlation-ID the service answered with.
//
// The bodies are checked against insight.yaml's schemas with the shape checks below, written to match
// them field for field: required fields, no others (additionalProperties false), integer minimums, the
// completion rate's 0-100, dates, and a withheld figure's nulls. The smoke image has no YAML or schema
// library, as event-schema.ts explains; Insight's own tests check every response with the full contract.
import { GATEWAY_URL } from './assert.ts';

export const INSIGHTS_URL = `${GATEWAY_URL}/api/insights`;

export const ACTIVITY_TYPES = ['exercise', 'hydration', 'sleep', 'mindfulness', 'nutrition'] as const;

export interface CallResult<T> {
  status: number;
  body: T;
  correlationId: string | null;
}

export interface MemberFigure {
  done: number;
  missed: number;
  completionRate: number | null;
  completed: number;
}

export interface MemberAnalytics {
  from: string;
  to: string;
  activityType: string | null;
  total: MemberFigure;
  days: Array<MemberFigure & { date: string }>;
  activityTypes: Array<{
    activityType: string;
    total: MemberFigure;
    days: Array<MemberFigure & { date: string }>;
    streakTrend: Array<{ date: string; streak: number }>;
    longestRunInRange: number;
    bestStreak: number;
  }>;
}

export interface TeamFigure {
  withheld: boolean;
  contributors: number | null;
  done: number | null;
  missed: number | null;
  completionRate: number | null;
}

export interface TeamAnalytics {
  teamId: string;
  from: string;
  to: string;
  activityType: string | null;
  minimumGroupSize: number;
  total: TeamFigure;
  days: Array<TeamFigure & { date: string }>;
  activityTypes: Array<{ activityType: string; total: TeamFigure; days: Array<TeamFigure & { date: string }> }>;
}

export interface AnalyticsQuery {
  today: string;
  from: string;
  to: string;
  activityType?: string;
}

/** Sends one GET with a bearer token, and a correlation ID when given. */
export async function getJson<T>(url: string, token: string, correlationId?: string, timeoutMs = 10_000): Promise<CallResult<T>> {
  const headers: Record<string, string> = { Accept: 'application/json', Authorization: `Bearer ${token}` };
  if (correlationId) {
    headers['X-Correlation-ID'] = correlationId;
  }
  const response = await fetch(url, { headers, signal: AbortSignal.timeout(timeoutMs) });
  const text = await response.text();
  return {
    status: response.status,
    body: (text === '' ? undefined : JSON.parse(text)) as T,
    correlationId: response.headers.get('x-correlation-id'),
  };
}

const search = (query: AnalyticsQuery) => {
  const params = new URLSearchParams({ today: query.today, from: query.from, to: query.to });
  if (query.activityType) {
    params.set('activityType', query.activityType);
  }
  return params.toString();
};

export const insightApi = {
  getMine(token: string, query: AnalyticsQuery, correlationId?: string) {
    return getJson<MemberAnalytics>(`${INSIGHTS_URL}/me?${search(query)}`, token, correlationId);
  },
  getTeam(token: string, teamId: string, query: AnalyticsQuery, correlationId?: string) {
    return getJson<TeamAnalytics>(`${INSIGHTS_URL}/teams/${teamId}?${search(query)}`, token, correlationId);
  },
};

// --- Shape checks (insight.yaml components.schemas) ---------------------------------------------------

const DATE = /^\d{4}-\d{2}-\d{2}$/;
const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

type Problems = string[];

function keys(value: unknown, required: readonly string[], at: string, problems: Problems): value is Record<string, unknown> {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) {
    problems.push(`${at}: not an object`);
    return false;
  }
  const actual = Object.keys(value).sort();
  const expected = [...required].sort();
  if (actual.join(',') !== expected.join(',')) {
    problems.push(`${at}: fields ${actual.join(',')}, expected ${expected.join(',')}`);
  }
  return true;
}

function integer(value: unknown, at: string, problems: Problems, min = 0, max = Number.MAX_SAFE_INTEGER, nullable = false): void {
  if (value === null && nullable) {
    return;
  }
  if (typeof value !== 'number' || !Number.isInteger(value) || value < min || value > max) {
    problems.push(`${at}: ${JSON.stringify(value)} is not an integer from ${min}${max === Number.MAX_SAFE_INTEGER ? '' : ` to ${max}`}`);
  }
}

function date(value: unknown, at: string, problems: Problems): void {
  if (typeof value !== 'string' || !DATE.test(value)) {
    problems.push(`${at}: ${JSON.stringify(value)} is not a date`);
  }
}

function activityType(value: unknown, at: string, problems: Problems, nullable = false): void {
  if (!(nullable && value === null) && !ACTIVITY_TYPES.includes(value as (typeof ACTIVITY_TYPES)[number])) {
    problems.push(`${at}: ${JSON.stringify(value)} is not an activity type`);
  }
}

function array(value: unknown, at: string, problems: Problems): unknown[] {
  if (!Array.isArray(value)) {
    problems.push(`${at}: not an array`);
    return [];
  }
  return value;
}

const MEMBER_FIGURE = ['done', 'missed', 'completionRate', 'completed'] as const;

function memberFigure(value: unknown, at: string, problems: Problems, withDate: boolean): void {
  if (!keys(value, withDate ? ['date', ...MEMBER_FIGURE] : MEMBER_FIGURE, at, problems)) return;
  if (withDate) date(value.date, `${at}.date`, problems);
  integer(value.done, `${at}.done`, problems);
  integer(value.missed, `${at}.missed`, problems);
  integer(value.completed, `${at}.completed`, problems);
  integer(value.completionRate, `${at}.completionRate`, problems, 0, 100, true);
}

/** Problems with a `MemberAnalytics` body; empty when it matches insight.yaml. */
export function checkMemberAnalytics(body: unknown): string[] {
  const problems: Problems = [];
  if (!keys(body, ['from', 'to', 'activityType', 'total', 'days', 'activityTypes'], 'MemberAnalytics', problems)) return problems;
  date(body.from, 'from', problems);
  date(body.to, 'to', problems);
  activityType(body.activityType, 'activityType', problems, true);
  memberFigure(body.total, 'total', problems, false);
  array(body.days, 'days', problems).forEach((day, i) => memberFigure(day, `days[${i}]`, problems, true));
  array(body.activityTypes, 'activityTypes', problems).forEach((type, i) => {
    const at = `activityTypes[${i}]`;
    if (!keys(type, ['activityType', 'total', 'days', 'streakTrend', 'longestRunInRange', 'bestStreak'], at, problems)) return;
    activityType(type.activityType, `${at}.activityType`, problems);
    memberFigure(type.total, `${at}.total`, problems, false);
    array(type.days, `${at}.days`, problems).forEach((day, j) => memberFigure(day, `${at}.days[${j}]`, problems, true));
    array(type.streakTrend, `${at}.streakTrend`, problems).forEach((point, j) => {
      if (!keys(point, ['date', 'streak'], `${at}.streakTrend[${j}]`, problems)) return;
      date(point.date, `${at}.streakTrend[${j}].date`, problems);
      integer(point.streak, `${at}.streakTrend[${j}].streak`, problems);
    });
    integer(type.longestRunInRange, `${at}.longestRunInRange`, problems);
    integer(type.bestStreak, `${at}.bestStreak`, problems);
  });
  return problems;
}

const TEAM_FIGURE = ['withheld', 'contributors', 'done', 'missed', 'completionRate'] as const;

function teamFigure(value: unknown, at: string, problems: Problems, withDate: boolean): void {
  if (!keys(value, withDate ? ['date', ...TEAM_FIGURE] : TEAM_FIGURE, at, problems)) return;
  if (withDate) date(value.date, `${at}.date`, problems);
  if (value.withheld === true) {
    for (const field of ['contributors', 'done', 'missed', 'completionRate']) {
      if (value[field] !== null) problems.push(`${at}.${field}: a withheld figure holds ${JSON.stringify(value[field])}`);
    }
  } else if (value.withheld === false) {
    integer(value.contributors, `${at}.contributors`, problems, 3);
    integer(value.done, `${at}.done`, problems);
    integer(value.missed, `${at}.missed`, problems);
    integer(value.completionRate, `${at}.completionRate`, problems, 0, 100);
  } else {
    problems.push(`${at}.withheld: ${JSON.stringify(value.withheld)} is not a boolean`);
  }
}

/** Problems with a `TeamAnalytics` body; empty when it matches insight.yaml. */
export function checkTeamAnalytics(body: unknown): string[] {
  const problems: Problems = [];
  if (!keys(body, ['teamId', 'from', 'to', 'activityType', 'minimumGroupSize', 'total', 'days', 'activityTypes'], 'TeamAnalytics', problems)) {
    return problems;
  }
  if (typeof body.teamId !== 'string' || !UUID.test(body.teamId)) problems.push(`teamId: ${JSON.stringify(body.teamId)} is not a UUID`);
  date(body.from, 'from', problems);
  date(body.to, 'to', problems);
  activityType(body.activityType, 'activityType', problems, true);
  if (body.minimumGroupSize !== 3) problems.push(`minimumGroupSize: ${JSON.stringify(body.minimumGroupSize)}, expected 3`);
  teamFigure(body.total, 'total', problems, false);
  array(body.days, 'days', problems).forEach((day, i) => teamFigure(day, `days[${i}]`, problems, true));
  array(body.activityTypes, 'activityTypes', problems).forEach((type, i) => {
    const at = `activityTypes[${i}]`;
    if (!keys(type, ['activityType', 'total', 'days'], at, problems)) return;
    activityType(type.activityType, `${at}.activityType`, problems);
    teamFigure(type.total, `${at}.total`, problems, false);
    array(type.days, `${at}.days`, problems).forEach((day, j) => teamFigure(day, `${at}.days[${j}]`, problems, true));
  });
  return problems;
}

/** Every UUID in a body, lower-cased. */
export function uuidsIn(body: unknown): string[] {
  return [...new Set((JSON.stringify(body).match(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/gi) ?? []).map((id) => id.toLowerCase()))];
}
