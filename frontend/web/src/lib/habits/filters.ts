// The habit pages' filters in the URL (specs/003 data-model.md section 9, FR-030): the habit list,
// the team's habits and the history. Unknown values fall back to the defaults, and default values
// are left out of the URL.
import type { EntryStatus } from '#lib/api/types.ts';
import { UUID } from '#lib/core/constants.ts';
import { addDays, isIsoDate } from '#lib/core/dates.ts';
import { readPage, readQuery, readType, writeCommon } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { DEFAULT_HABIT_STATUSES, DEFAULT_HISTORY_DAYS, ENTRY_STATUSES, HABIT_STATUSES } from './constants.ts';
import type { DayRange, HabitFilters, HistoryFilters, TeamHabitFilters } from './types.ts';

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
  const isDefault =
    statuses.length === DEFAULT_HABIT_STATUSES.length && DEFAULT_HABIT_STATUSES.every((s) => statuses.includes(s));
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
  writeCommon(params, filters);
  return params;
}

/** The default history range: the last 30 days, today included. */
export function defaultHistoryRange(today: string): DayRange {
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
