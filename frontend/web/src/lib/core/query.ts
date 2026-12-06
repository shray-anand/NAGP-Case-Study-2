// Reading and writing a list page's filters in its URL (specs/003 data-model.md section 9): the URL
// is the source of truth, so a reload or a shared link restores the view. Unknown values fall back
// to the defaults, and default values are left out of the URL.
import type { ActivityType } from '#lib/api/types.ts';
import { isActivityType } from '#lib/habits/activity-types.ts';
import { MAX_SEARCH_LENGTH, WHOLE_NUMBER } from './constants.ts';
import type { PageCounts, QueryParams } from './types.ts';

/** The `page` parameter: a whole number from 1, else 1. */
export function readPage(params: QueryParams): number {
  const raw = params.get('page') ?? '';
  return WHOLE_NUMBER.test(raw) && Number(raw) >= 1 ? Number(raw) : 1;
}

/** The `type` parameter: a known activity type, else all. */
export function readType(params: QueryParams): ActivityType | '' {
  const raw = params.get('type');
  return isActivityType(raw) ? raw : '';
}

/** The `q` parameter, cut to the search limit. */
export function readQuery(params: QueryParams): string {
  return (params.get('q') ?? '').slice(0, MAX_SEARCH_LENGTH);
}

/** Sets `q`, `type` and `page` when they differ from their defaults. */
export function writeCommon(params: URLSearchParams, filters: { q?: string; type: string; page: number }): void {
  if (filters.q?.trim()) params.set('q', filters.q.trim());
  if (filters.type) params.set('type', filters.type);
  if (filters.page > 1) params.set('page', String(filters.page));
}

/** `path` with `params` as its query, or just `path` when there are none. */
export function withQuery(path: string, params: URLSearchParams): string {
  const search = params.toString();
  return search ? `${path}?${search}` : path;
}

/** The last page number of a list, at least 1; 1 until the list is read. */
export function lastPageOf(counts: PageCounts | null | undefined): number {
  return counts ? Math.max(1, Math.ceil(counts.total / counts.pageSize)) : 1;
}
