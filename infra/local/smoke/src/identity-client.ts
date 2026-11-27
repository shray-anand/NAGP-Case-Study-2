// Identity calls through the gateway, shared by the identity and signin-load checks.
import { readFile } from 'node:fs/promises';
import { GATEWAY_URL, expect, expectEqual } from './assert.ts';

export const IDENTITY_URL = `${GATEWAY_URL}/api/identity`;
export const ADMIN_EMAIL = 'admin@teampulse.local';
const SECRETS_DIR = process.env.SECRETS_DIR ?? '/run/secrets/teampulse';

/** The initial administrator's password, from the smoke consumer's own secret volume. */
export async function adminPassword(): Promise<string> {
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
