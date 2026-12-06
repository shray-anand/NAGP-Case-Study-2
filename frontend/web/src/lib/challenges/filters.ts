// The challenge list's filters in the URL (specs/005 data-model.md section 18, FR-025). Unknown
// values are dropped; with no valid `status`, active and upcoming. Default values are left out.
import { isIsoDate } from '#lib/core/dates.ts';
import { readPage, readType } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { CHALLENGE_STATUSES, DEFAULT_CHALLENGE_STATUSES } from './constants.ts';
import type { ChallengeFilters } from './types.ts';
import type { ChallengeStatus } from '#lib/api/types.ts';

/** Whether `statuses` are the default two, in any order. */
function isDefaultChallengeStatuses(statuses: readonly ChallengeStatus[]): boolean {
  return (
    statuses.length === DEFAULT_CHALLENGE_STATUSES.length &&
    DEFAULT_CHALLENGE_STATUSES.every((s) => statuses.includes(s))
  );
}

/** The challenge list's filters from the URL. Dates must be real YYYY-MM-DD dates. */
export function readChallengeFilters(params: QueryParams): ChallengeFilters {
  const statuses = CHALLENGE_STATUSES.filter((s) => params.getAll('status').includes(s));
  const from = params.get('from') ?? '';
  const to = params.get('to') ?? '';
  return {
    status: statuses.length > 0 && !isDefaultChallengeStatuses(statuses) ? statuses : [...DEFAULT_CHALLENGE_STATUSES],
    activityType: readType(params),
    from: isIsoDate(from) ? from : '',
    to: isIsoDate(to) ? to : '',
    page: readPage(params),
  };
}

/** The challenge list's filters as a query, leaving out defaults. Statuses repeat in their canonical order. */
export function writeChallengeFilters(filters: ChallengeFilters): URLSearchParams {
  const params = new URLSearchParams();
  const statuses = CHALLENGE_STATUSES.filter((s) => filters.status.includes(s));
  if (statuses.length > 0 && !isDefaultChallengeStatuses(statuses)) {
    for (const status of statuses) {
      params.append('status', status);
    }
  }
  if (filters.activityType) params.set('type', filters.activityType);
  if (filters.from) params.set('from', filters.from);
  if (filters.to) params.set('to', filters.to);
  if (filters.page > 1) params.set('page', String(filters.page));
  return params;
}
