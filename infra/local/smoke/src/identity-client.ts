// Identity calls through the gateway, shared by the identity and signin-load checks.
import { randomBytes } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import { GATEWAY_URL, expect, expectEqual } from './assert.ts';

export const IDENTITY_URL = `${GATEWAY_URL}/api/identity`;
export const ADMIN_EMAIL = 'admin@teampulse.local';
/** The team every smoke user joins. */
export const SMOKE_TEAM = 'Smoke Checks';
const SECRETS_DIR = process.env.SECRETS_DIR ?? '/run/secrets/teampulse';

/**
 * The initial administrator's password: `INITIAL_ADMIN_PASSWORD` when set (the cloud check, specs/
 * 008-aws-deployment contracts/cloud-verification.md), otherwise the smoke consumer's own secret volume.
 */
export async function adminPassword(): Promise<string> {
  const fromEnvironment = process.env.INITIAL_ADMIN_PASSWORD?.trim();
  if (fromEnvironment) {
    return fromEnvironment;
  }
  return (await readFile(`${SECRETS_DIR}/InitialAdmin__Password`, 'utf8')).trim();
}

export interface Claims {
  sub: string;
  role: string;
  team_id: string;
  managed_team_id?: string;
  exp: number;
  iat: number;
}

/** The token payload. The signature is the services' job; this only reads the claims. */
export function claims(token: string): Claims {
  const payload = token.split('.')[1];
  expect(payload, 'the token has no payload');
  return JSON.parse(Buffer.from(payload, 'base64url').toString('utf8')) as Claims;
}

/** Sends a JSON request, with a bearer token when given. */
export async function call(
  method: 'GET' | 'POST' | 'PUT',
  path: string,
  options: { token?: string; body?: unknown; timeoutMs?: number } = {},
): Promise<Response> {
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.token) {
    headers.Authorization = `Bearer ${options.token}`;
  }
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  return fetch(`${IDENTITY_URL}${path}`, {
    method,
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    signal: AbortSignal.timeout(options.timeoutMs ?? 10_000),
    redirect: 'manual',
  });
}

/** Signs in and returns the access token, failing the step unless the response is 200. */
export async function signIn(email: string, password: string): Promise<string> {
  const response = await call('POST', '/sessions', { body: { email, password } });
  const body = (await response.json()) as { accessToken?: string };
  expectEqual(response.status, 200, `sign-in status for ${email.startsWith('smoke-') ? 'the smoke user' : 'the administrator'}`);
  expect(typeof body.accessToken === 'string', 'the session has an accessToken');
  return body.accessToken!;
}

/** Finds the smoke team in every page of a team list. */
export async function findTeam(path: string, token?: string): Promise<Record<string, unknown> | undefined> {
  for (let page = 1; ; page++) {
    const response = await call('GET', `${path}?page=${page}&pageSize=100`, { token });
    expectEqual(response.status, 200, `GET ${path} status`);
    const body = (await response.json()) as { items: Array<Record<string, unknown>>; total: number };
    const team = body.items.find((t) => t.name === SMOKE_TEAM);
    if (team || body.items.length === 0 || page * 100 >= body.total) {
      return team;
    }
  }
}

/** The smoke team's ID, creating the team as the administrator when it doesn't exist yet. */
export async function ensureSmokeTeam(adminToken: string): Promise<string> {
  const created = await call('POST', '/admin/teams', { token: adminToken, body: { name: SMOKE_TEAM } });
  expect(created.status === 201 || created.status === 409, `create team: expected 201 or 409, got ${created.status}`);
  const team = await findTeam('/teams');
  expect(team, `"${SMOKE_TEAM}" is not in GET /api/identity/teams`);
  return String(team.id);
}

/** A smoke user, registered into a team: its session and the generated credentials. */
export interface SmokeUser {
  token: string;
  userId: string;
  email: string;
  password: string;
}

/** Registers a new employee into `teamId` with a random address and password. */
export async function registerSmokeUser(teamId: string, displayName = 'Smoke Check'): Promise<SmokeUser> {
  const email = `smoke-${randomBytes(6).toString('hex')}@teampulse.local`;
  const password = randomBytes(15).toString('base64url');
  const response = await call('POST', '/registrations', {
    body: { email, displayName, password, teamId },
    timeoutMs: 30_000,
  });
  expectEqual(response.status, 201, 'registration status');
  const token = ((await response.json()) as { accessToken: string }).accessToken;
  return { token, userId: claims(token).sub, email, password };
}
