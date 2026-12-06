// The nine Identity operations (contracts/openapi/identity.yaml).
import { ADMIN_PAGE_SIZE, IDENTITY_PATH, MAX_PAGE_SIZE } from './constants.ts';
import { request } from './http.ts';
import type {
  Account,
  AdminTeam,
  AdminTeamPage,
  AdminUser,
  AdminUserPage,
  AdminUserQuery,
  Schemas,
  SessionResponse,
  TeamPage,
  TeamRef,
} from './types.ts';

/** A user's path under the administration API. */
const userPath = (userId: string): string => `${IDENTITY_PATH}/admin/users/${encodeURIComponent(userId)}`;

/** Every team, reading GET /teams a page of MAX_PAGE_SIZE at a time, for the team choices. */
async function allTeams(): Promise<TeamRef[]> {
  const teams: TeamRef[] = [];
  for (let page = 1; ; page++) {
    const result = await request<TeamPage>(`${IDENTITY_PATH}/teams`, {
      auth: false,
      query: { page, pageSize: MAX_PAGE_SIZE },
    });
    teams.push(...result.items);
    if (result.items.length === 0 || teams.length >= result.total) {
      return teams;
    }
  }
}

/** Sign-in, registration, the caller's account, teams and the administration of users and teams. */
export const identityApi = {
  signIn: (body: Schemas['SignInRequest']): Promise<SessionResponse> =>
    request<SessionResponse>(`${IDENTITY_PATH}/sessions`, { method: 'POST', body, auth: false }),
  register: (body: Schemas['RegistrationRequest']): Promise<SessionResponse> =>
    request<SessionResponse>(`${IDENTITY_PATH}/registrations`, { method: 'POST', body, auth: false }),
  me: (): Promise<Account> => request<Account>(`${IDENTITY_PATH}/me`),
  allTeams,
  listTeams: (page = 1, pageSize = MAX_PAGE_SIZE): Promise<TeamPage> =>
    request<TeamPage>(`${IDENTITY_PATH}/teams`, { auth: false, query: { page, pageSize } }),
  adminListTeams: (page = 1, pageSize = ADMIN_PAGE_SIZE): Promise<AdminTeamPage> =>
    request<AdminTeamPage>(`${IDENTITY_PATH}/admin/teams`, { query: { page, pageSize } }),
  adminCreateTeam: (body: Schemas['CreateTeamRequest']): Promise<AdminTeam> =>
    request<AdminTeam>(`${IDENTITY_PATH}/admin/teams`, { method: 'POST', body }),
  adminListUsers: (filters: AdminUserQuery): Promise<AdminUserPage> =>
    request<AdminUserPage>(`${IDENTITY_PATH}/admin/users`, { query: { ...filters } }),
  adminSetRole: (userId: string, body: Schemas['SetRoleRequest']): Promise<AdminUser> =>
    request<AdminUser>(`${userPath(userId)}/role`, { method: 'PUT', body }),
  adminSetStatus: (userId: string, body: Schemas['SetStatusRequest']): Promise<AdminUser> =>
    request<AdminUser>(`${userPath(userId)}/status`, { method: 'PUT', body }),
};
