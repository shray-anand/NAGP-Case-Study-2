// The Identity API client (research R12): typed with the types generated from
// contracts/openapi/identity.yaml, a bearer header from the session, the 401 rule from
// contracts/web-routes.md, and problem details parsed into ApiProblem.
import { goto } from '$app/navigation';
import { session } from '#lib/session.svelte.ts';
import { signInUrl } from '#lib/return-to.ts';
import type { components } from './generated/identity';

export type Schemas = components['schemas'];
export type SessionResponse = Schemas['Session'];
export type Account = Schemas['Account'];
export type TeamPage = Schemas['TeamPage'];
export type AdminTeam = Schemas['AdminTeam'];
export type AdminTeamPage = Schemas['AdminTeamPage'];
export type AdminUser = Schemas['AdminUser'];
export type AdminUserPage = Schemas['AdminUserPage'];
export type Role = Schemas['Role'];
export type AccountStatus = Schemas['AccountStatus'];

/** Shown for network failures and server errors, with the correlation ID for support. */
export const GENERIC_ERROR = 'Something went wrong. Try again.';

/** A failed API call. `detail` is safe to show; `fieldErrors` come from a 400 ValidationProblem. */
export class ApiProblem extends Error {
  readonly status: number;
  readonly detail: string;
  readonly fieldErrors: Record<string, string[]>;
  readonly correlationId: string | null;

  constructor(status: number, detail: string, fieldErrors: Record<string, string[]> = {}, correlationId: string | null = null) {
    super(detail);
    this.name = 'ApiProblem';
    this.status = status;
    this.detail = detail;
    this.fieldErrors = fieldErrors;
    this.correlationId = correlationId;
  }

  /** The message to show: the detail, plus the correlation ID for unexpected failures. */
  get displayMessage(): string {
    return this.detail === GENERIC_ERROR && this.correlationId
      ? `${GENERIC_ERROR} (Reference: ${this.correlationId})`
      : this.detail;
  }
}

interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT';
  body?: unknown;
  /** Send the session's token. Sign-in and registration don't. */
  auth?: boolean;
  query?: Record<string, string | number | null | undefined>;
}

/** Calls the API and returns the parsed JSON body, or throws ApiProblem. */
export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { method = 'GET', body, auth = true, query } = options;
  const headers: Record<string, string> = { Accept: 'application/json' };
  const token = auth ? session.accessToken : null;
  if (token) {
    headers.Authorization = `Bearer ${token}`;
  }
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }

  let response: Response;
  try {
    response = await fetch(withQuery(path, query), {
      method,
      headers,
      body: body === undefined ? undefined : JSON.stringify(body),
    });
  } catch {
    throw new ApiProblem(0, GENERIC_ERROR);
  }

  if (response.ok) {
    return (await response.json()) as T;
  }

  // FR-035: a request that carried the session and got 401 means the session has ended.
  if (response.status === 401 && token) {
    session.signOut();
    await goto(signInUrl(new URL(window.location.href)), { replace: true });
  }

  throw await toProblem(response);
}

function withQuery(path: string, query: RequestOptions['query']): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query ?? {})) {
    if (value !== null && value !== undefined && value !== '') {
      params.set(key, String(value));
    }
  }
  const search = params.toString();
  return search ? `${path}?${search}` : path;
}

async function toProblem(response: Response): Promise<ApiProblem> {
  const headerId = response.headers.get('x-correlation-id');
  if (response.status >= 500) {
    return new ApiProblem(response.status, GENERIC_ERROR, {}, headerId);
  }
  let problem: Record<string, unknown> = {};
  try {
    problem = (await response.json()) as Record<string, unknown>;
  } catch {
    // Not JSON: fall back to the generic message below.
  }
  const detail = typeof problem.detail === 'string' && problem.detail ? problem.detail : GENERIC_ERROR;
  const correlationId = typeof problem.correlationId === 'string' ? problem.correlationId : headerId;
  return new ApiProblem(response.status, detail, fieldErrors(problem.errors), correlationId);
}

function fieldErrors(errors: unknown): Record<string, string[]> {
  if (typeof errors !== 'object' || errors === null) {
    return {};
  }
  const result: Record<string, string[]> = {};
  for (const [field, messages] of Object.entries(errors)) {
    if (Array.isArray(messages)) {
      result[field] = messages.filter((m): m is string => typeof m === 'string');
    }
  }
  return result;
}

const BASE = '/api/identity';

/** The nine Identity operations. */
export const identityApi = {
  signIn: (body: Schemas['SignInRequest']) =>
    request<SessionResponse>(`${BASE}/sessions`, { method: 'POST', body, auth: false }),
  register: (body: Schemas['RegistrationRequest']) =>
    request<SessionResponse>(`${BASE}/registrations`, { method: 'POST', body, auth: false }),
  me: () => request<Account>(`${BASE}/me`),
  listTeams: (page = 1, pageSize = 100) =>
    request<TeamPage>(`${BASE}/teams`, { auth: false, query: { page, pageSize } }),
  adminListTeams: (page = 1, pageSize = 20) =>
    request<AdminTeamPage>(`${BASE}/admin/teams`, { query: { page, pageSize } }),
  adminCreateTeam: (body: Schemas['CreateTeamRequest']) =>
    request<AdminTeam>(`${BASE}/admin/teams`, { method: 'POST', body }),
  adminListUsers: (filters: { teamId?: string; role?: string; status?: string; page?: number; pageSize?: number }) =>
    request<AdminUserPage>(`${BASE}/admin/users`, { query: filters }),
  adminSetRole: (userId: string, body: Schemas['SetRoleRequest']) =>
    request<AdminUser>(`${BASE}/admin/users/${encodeURIComponent(userId)}/role`, { method: 'PUT', body }),
  adminSetStatus: (userId: string, body: Schemas['SetStatusRequest']) =>
    request<AdminUser>(`${BASE}/admin/users/${encodeURIComponent(userId)}/status`, { method: 'PUT', body }),
};
