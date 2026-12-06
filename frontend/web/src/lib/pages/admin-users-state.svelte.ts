// /admin/users (specs/002 US4, FR-024): the URL-driven filters, one page of accounts, each row's
// role controls, and role and status changes confirmed first. A change applies at the user's next
// sign-in; the Identity service refuses anything an administrator may not do.
import { ROLES, USER_PAGE_SIZE } from '#lib/admin/constants.ts';
import { readAdminUserFilters, writeAdminUserFilters } from '#lib/admin/filters.ts';
import type { AdminUserFilters, PendingChange, RoleEdit } from '#lib/admin/types.ts';
import { identityApi } from '#lib/api/identity.ts';
import type { AdminUser, AdminUserPage } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { toRowMessage } from '#lib/core/errors.ts';
import { lastPageOf, withQuery } from '#lib/core/query.ts';
import type { QueryParams } from '#lib/core/types.ts';
import { adminMessages as m } from '#lib/messages/admin.ts';
import type { TeamRef } from '#lib/api/types.ts';

/** The users page's filters, accounts and pending changes. */
export class AdminUsersState {
  filters = $state() as AdminUserFilters;
  readonly teams = new Area<TeamRef[]>();
  readonly users = new Area<AdminUserPage>();
  edits = $state<Record<string, RoleEdit>>({});
  rowErrors = $state<Record<string, string>>({});
  rowNotices = $state<Record<string, string>>({});
  busy = $state<string | null>(null);
  pending = $state<PendingChange | null>(null);

  constructor(params: QueryParams) {
    this.filters = readAdminUserFilters(params);
  }

  /** The page's URL for the current filters. */
  get url(): string {
    return withQuery('/admin/users', writeAdminUserFilters(this.filters));
  }

  /** The last page number, at least 1. */
  get lastPage(): number {
    return lastPageOf(this.users.value);
  }

  /** Reads the team names, for the filter and the managed-team choice; a failure leaves them out. */
  loadTeams(): Promise<void> {
    return this.teams.run(() => identityApi.allTeams().catch(() => []));
  }

  /** Reads the page of accounts and resets each row's controls to its saved role. */
  async load(): Promise<void> {
    const { teamId, role, status, page } = $state.snapshot(this.filters);
    const query = { teamId: teamId || undefined, role: role || undefined, status: status || undefined, page };
    await this.users.run(
      () => identityApi.adminListUsers({ ...query, pageSize: USER_PAGE_SIZE }),
      (result) => result.items.length === 0,
    );
    const items = this.users.value?.items ?? [];
    this.edits = Object.fromEntries(items.map((user) => [user.id, this.#editOf(user)]));
    this.rowErrors = {};
  }

  /** Changes filters; any change but the page's goes back to the first page. */
  change(changes: Partial<AdminUserFilters>): void {
    this.filters = { ...this.filters, page: 1, ...changes };
  }

  /** Moves `by` pages. */
  turn(by: number): void {
    this.filters.page += by;
  }

  /** Asks to confirm a role or status change for `user`. */
  ask(kind: PendingChange['kind'], user: AdminUser): void {
    this.pending = { kind, user };
  }

  /** The administrator cancelled the change. */
  cancel(): void {
    this.pending = null;
  }

  /** Makes the confirmed change, then shows its result in the row. */
  async confirm(): Promise<void> {
    const change = this.pending;
    this.pending = null;
    if (change?.kind === 'role') {
      await this.#change(change.user, () => this.#saveRole(change.user), m.roleSaved);
    } else if (change) {
      const status = change.user.status === 'active' ? 'deactivated' : 'active';
      const done = status === 'active' ? m.reactivated : m.deactivated;
      await this.#change(change.user, () => identityApi.adminSetStatus(change.user.id, { status }), done);
    }
  }

  /** The role controls of a saved account. */
  #editOf(user: AdminUser): RoleEdit {
    return { role: ROLES.find((role) => role === user.role) ?? 'employee', managedTeamId: user.managedTeam?.id ?? '' };
  }

  /** Saves the row's role; a managed team only for a manager. */
  #saveRole(user: AdminUser): Promise<AdminUser> {
    const edit = this.edits[user.id] ?? this.#editOf(user);
    const managedTeamId = edit.role === 'manager' ? edit.managedTeamId || null : null;
    return identityApi.adminSetRole(user.id, { role: edit.role, managedTeamId });
  }

  /** Runs one row's change: the row is busy meanwhile, then shows the notice or the error. */
  async #change(user: AdminUser, action: () => Promise<AdminUser>, done: string): Promise<void> {
    this.busy = user.id;
    this.rowErrors[user.id] = '';
    this.rowNotices[user.id] = '';
    try {
      const updated = await action();
      const page = this.users.value;
      if (page) {
        this.users.replace({ ...page, items: page.items.map((item) => (item.id === updated.id ? updated : item)) });
      }
      this.edits[updated.id] = this.#editOf(updated);
      this.rowNotices[user.id] = done;
    } catch (error) {
      this.rowErrors[user.id] = toRowMessage(error);
    } finally {
      this.busy = null;
    }
  }
}
