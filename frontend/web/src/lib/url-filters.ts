// Filter state <-> URL query for the habit pages (specs/003-habits-activity-logging data-model.md
// section 9, FR-030). The URL is the source of truth: each page reads its filters from it on load,
// so a reload or a shared link restores the view. Unknown values fall back to the defaults, and
// default values are left out of the URL.
import type { ActivityType, EntryStatus, HabitStatus } from './api/client.ts';
import { isActivityType } from './activity-types.ts';
import { addDays, isIsoDate } from './dates.ts';

export const HABIT_STATUSES: readonly HabitStatus[] = ['active', 'completed', 'archived'];
export const DEFAULT_HABIT_STATUSES: readonly HabitStatus[] = ['active', 'completed'];
export const ENTRY_STATUSES: readonly EntryStatus[] = ['done', 'missed'];

/** How many days the history shows by default, today included. */
export const DEFAULT_HISTORY_DAYS = 30;

/** What the readers need from a query: SvelteKit's `page.url.searchParams` is read-only. */
export type QueryParams = Pick<URLSearchParams, 'get' | 'getAll'>;

/** `/habits`: q, type, repeatable status, page. */
export interface HabitFilters {
  q: string;
  type: ActivityType | '';
  status: HabitStatus[];
  page: number;
}

/** `/habits/team`: q, type, page. The team list always shows active and completed habits. */
export interface TeamHabitFilters {
  q: string;
  type: ActivityType | '';
  page: number;
}

/** `/habits/history`: habit, type, status, from, to, page. */
export interface HistoryFilters {
  habit: string;
  type: ActivityType | '';
  status: EntryStatus | '';
  from: string;
  to: string;
  page: number;
}

const UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

function readPage(params: QueryParams): number {
  const raw = params.get('page') ?? '';
  return /^\d+$/.test(raw) && Number(raw) >= 1 ? Number(raw) : 1;
}

function readType(params: QueryParams): ActivityType | '' {
  const raw = params.get('type');
  return isActivityType(raw) ? raw : '';
}

function readQuery(params: QueryParams): string {
  return (params.get('q') ?? '').slice(0, 80);
}

/** The habit list's filters from the URL. With no valid `status`, active and completed. */
export function readHabitFilters(params: QueryParams): HabitFilters {
  const statuses = HABIT_STATUSES.filter((s) => params.getAll('status').includes(s));
  return {
    q: readQuery(params),
    type: readType(params),
    status: statuses.length > 0 ? statuses : [...DEFAULT_HABIT_STATUSES],
    page: readPage(params),
  };
}

/** The habit list's filters as a query, leaving out defaults. */
export function writeHabitFilters(filters: HabitFilters): URLSearchParams {
  const params = new URLSearchParams();
  if (filters.q.trim()) params.set('q', filters.q.trim());
  if (filters.type) params.set('type', filters.type);
  const statuses = HABIT_STATUSES.filter((s) => filters.status.includes(s));
  const isDefault = statuses.length === DEFAULT_HABIT_STATUSES.length && DEFAULT_HABIT_STATUSES.every((s) => statuses.includes(s));
  if (statuses.length > 0 && !isDefault) {
    for (const status of statuses) {
      params.append('status', status);
    }
  }
  if (filters.page > 1) params.set('page', String(filters.page));
  return params;
}

/** The team list's filters from the URL. */
export function readTeamHabitFilters(params: QueryParams): TeamHabitFilters {
  return { q: readQuery(params), type: readType(params), page: readPage(params) };
}

/** The team list's filters as a query, leaving out defaults. */
export function writeTeamHabitFilters(filters: TeamHabitFilters): URLSearchParams {
  const params = new URLSearchParams();
  if (filters.q.trim()) params.set('q', filters.q.trim());
  if (filters.type) params.set('type', filters.type);
  if (filters.page > 1) params.set('page', String(filters.page));
  return params;
}

/** The default history range: the last 30 days, today included. */
export function defaultHistoryRange(today: string): { from: string; to: string } {
  return { from: addDays(today, -(DEFAULT_HISTORY_DAYS - 1)), to: today };
}

/** The history's filters from the URL. A missing or malformed date is the default range's. */
export function readHistoryFilters(params: QueryParams, today: string): HistoryFilters {
  const range = defaultHistoryRange(today);
  const from = params.get('from') ?? '';
  const to = params.get('to') ?? '';
  const habit = params.get('habit') ?? '';
  const status = params.get('status');
  return {
    habit: UUID.test(habit) ? habit : '',
    type: readType(params),
    status: ENTRY_STATUSES.includes(status as EntryStatus) ? (status as EntryStatus) : '',
    from: isIsoDate(from) ? from : range.from,
    to: isIsoDate(to) ? to : range.to,
    page: readPage(params),
  };
}

/** The history's filters as a query, leaving out defaults (including the default range). */
export function writeHistoryFilters(filters: HistoryFilters, today: string): URLSearchParams {
  const range = defaultHistoryRange(today);
  const params = new URLSearchParams();
  if (filters.habit) params.set('habit', filters.habit);
  if (filters.type) params.set('type', filters.type);
  if (filters.status) params.set('status', filters.status);
  if (filters.from && filters.from !== range.from) params.set('from', filters.from);
  if (filters.to && filters.to !== range.to) params.set('to', filters.to);
  if (filters.page > 1) params.set('page', String(filters.page));
  return params;
}

/** `path` with `params` as its query, or just `path` when there are none. */
export function withQuery(path: string, params: URLSearchParams): string {
  const search = params.toString();
  return search ? `${path}?${search}` : path;
}
