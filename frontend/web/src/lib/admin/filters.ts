// /admin/users' filters in the URL (specs/002 US4, system design section 8): a filtered view can be
// bookmarked, shared and restored with Back. Unknown values mean "all"; defaults are left out.
import { readPage } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { ACCOUNT_STATUSES, ROLES } from './constants.ts';
import type { AdminUserFilters } from './types.ts';

/** The users list's filters from the URL. */
export function readAdminUserFilters(params: QueryParams): AdminUserFilters {
  const role = params.get('role');
  const status = params.get('status');
  return {
    teamId: params.get('teamId') ?? '',
    role: ROLES.find((r) => r === role) ?? '',
    status: ACCOUNT_STATUSES.find((s) => s === status) ?? '',
    page: readPage(params),
  };
}

/** The users list's filters as a query, leaving out defaults. */
export function writeAdminUserFilters(filters: AdminUserFilters): URLSearchParams {
  const params = new URLSearchParams();
  if (filters.teamId) params.set('teamId', filters.teamId);
  if (filters.role) params.set('role', filters.role);
  if (filters.status) params.set('status', filters.status);
  if (filters.page > 1) params.set('page', String(filters.page));
  return params;
}
