// The administration pages' types (specs/002 data-model.md, specs/005 data-model.md section 18).
import type { AccountStatus, AdminUser, Role } from '#lib/api/types.ts';
import type { AdminChallengesState } from '#lib/pages/admin-challenges-state.svelte.ts';
import type { AdminUsersState } from '#lib/pages/admin-users-state.svelte.ts';

/** /admin/users' filters, read from and written to the URL; '' is "all". */
export interface AdminUserFilters {
  teamId: string;
  role: Role | '';
  status: AccountStatus | '';
  page: number;
}

/** A row's role controls before they are saved. */
export interface RoleEdit {
  role: Role;
  managedTeamId: string;
}

/** A change waiting for the administrator's confirmation. */
export interface PendingChange {
  kind: 'role' | 'status';
  user: AdminUser;
}

/** The users page's parts: the page's state. */
export interface AdminUsersProps {
  users: AdminUsersState;
}

/** The admin challenges page's parts: the page's state. */
export interface AdminChallengesProps {
  admin: AdminChallengesState;
}
