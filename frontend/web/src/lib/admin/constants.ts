// The administration pages' fixed values (specs/002 US4, specs/005 US1): the roles and account
// statuses in the order the pages offer them, and the users list's page size.
import type { AccountStatus, Role } from '#lib/api/types.ts';

/** The roles, least access first. */
export const ROLES: readonly Role[] = ['employee', 'manager', 'admin'];

/** The account statuses. */
export const ACCOUNT_STATUSES: readonly AccountStatus[] = ['active', 'deactivated'];

/** The users list's page size. */
export const USER_PAGE_SIZE = 20;

/** The teams list's page size. */
export const TEAM_PAGE_SIZE = 20;

/** The challenges list's page size. */
export const CHALLENGE_ADMIN_PAGE_SIZE = 20;

/** The challenge form's target limits, as the input offers them; the service checks the real limit. */
export const TARGET_MIN = 1;
export const TARGET_MAX = 90;
