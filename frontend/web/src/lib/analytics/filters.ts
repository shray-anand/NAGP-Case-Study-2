// The analytics filters in the URL (specs/006-insights-manager-view data-model.md section 14): the
// URL is the source of truth, unknown or refused values fall back to the default (the last 30 days,
// all types), and defaults are left out.
import { isActivityType } from '#lib/habits/activity-types.ts';
import { addDays, isIsoDate } from '#lib/core/dates.ts';
import type { QueryParams } from '#lib/core/types.ts';
import {
  ANALYTICS_MAX_DAYS_BACK,
  ANALYTICS_MAX_RANGE_DAYS,
  DEFAULT_ANALYTICS_RANGE,
  PRESET_RANGES,
} from './constants.ts';
import type { AnalyticsFilters, DateRange, PresetRange } from './types.ts';

/** The days a preset covers, today included: "Last 7 days" is today and the 6 before. */
export function presetRange(range: PresetRange, today: string): DateRange {
  return { from: addDays(today, -(Number(range) - 1)), to: today };
}

/** Whether a custom range is one the service accepts: real dates, in order, within a year back and at most 90 days. */
export function isAllowedAnalyticsRange(from: string, to: string, today: string): boolean {
  return (
    isIsoDate(from) &&
    isIsoDate(to) &&
    from <= to &&
    to <= today &&
    from >= addDays(today, -ANALYTICS_MAX_DAYS_BACK) &&
    addDays(from, ANALYTICS_MAX_RANGE_DAYS - 1) >= to
  );
}

/** Whether `value` is one of the presets. */
function isPreset(value: string | null): value is PresetRange {
  return PRESET_RANGES.some((range) => range === value);
}

/**
 * The analytics filters from the URL. A preset derives `from` and `to` from `today`; a custom range
 * the service would refuse, or an unknown value, falls back to the default.
 */
export function readAnalyticsFilters(params: QueryParams, today: string): AnalyticsFilters {
  const type = params.get('activityType');
  const activityType = isActivityType(type) ? type : undefined;
  const range = params.get('range');
  if (range === 'custom') {
    const from = params.get('from') ?? '';
    const to = params.get('to') ?? '';
    if (isAllowedAnalyticsRange(from, to, today)) {
      return { activityType, range, from, to };
    }
  } else if (isPreset(range)) {
    return { activityType, range, ...presetRange(range, today) };
  }
  return { activityType, range: DEFAULT_ANALYTICS_RANGE, ...presetRange(DEFAULT_ANALYTICS_RANGE, today) };
}

/** The analytics filters as a query, leaving out defaults; `from` and `to` only for a custom range. */
export function writeAnalyticsFilters(filters: AnalyticsFilters): URLSearchParams {
  const params = new URLSearchParams();
  if (filters.activityType) params.set('activityType', filters.activityType);
  if (filters.range !== DEFAULT_ANALYTICS_RANGE) params.set('range', filters.range);
  if (filters.range === 'custom') {
    params.set('from', filters.from);
    params.set('to', filters.to);
  }
  return params;
}

/** `date` moved into [min, max]. */
function clamp(date: string, min: string, max: string): string {
  if (date < min) return min;
  return date > max ? max : date;
}

/**
 * A custom range after its start moves to `value`: the start kept within the last year, and the end
 * moved with it so the range stays in order and at most 90 days long.
 */
export function withFrom(range: DateRange, value: string, today: string): DateRange {
  const from = clamp(value, addDays(today, -ANALYTICS_MAX_DAYS_BACK), today);
  const latest = addDays(from, ANALYTICS_MAX_RANGE_DAYS - 1);
  return { from, to: clamp(range.to, from, latest < today ? latest : today) };
}

/** A custom range after its end moves to `value`, with the start moved the same way as in `withFrom`. */
export function withTo(range: DateRange, value: string, today: string): DateRange {
  const earliest = addDays(today, -ANALYTICS_MAX_DAYS_BACK);
  const to = clamp(value, earliest, today);
  const first = addDays(to, -(ANALYTICS_MAX_RANGE_DAYS - 1));
  return { from: clamp(range.from, first > earliest ? first : earliest, to), to };
}

/** /manager's query: the chosen team first, it being the page's main choice, then the filters. */
export function writeTeamViewFilters(teamId: string | null, filters: AnalyticsFilters): URLSearchParams {
  const params = new URLSearchParams(teamId ? { team: teamId } : {});
  for (const [key, value] of writeAnalyticsFilters(filters)) {
    params.append(key, value);
  }
  return params;
}
