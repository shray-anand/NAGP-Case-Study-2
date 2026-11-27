// Shared test helpers: unsigned tokens with TeamPulse claims, and fetch responses.
import { vi } from 'vitest';
import type { Account } from '#lib/api/client.ts';

export interface TokenClaims {
  sub?: string;
  role?: string;
  team_id?: string;
  managed_team_id?: string;
}

function base64Url(text: string): string {
  const bytes = new TextEncoder().encode(text);
  let binary = '';
  for (const byte of bytes) {
    binary += String.fromCharCode(byte);
  }
  return btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

/** A token whose payload carries `claims`. The app never checks signatures, so this one is fake. */
export function makeToken(claims: TokenClaims = {}): string {
  const payload = { sub: 'user-1', role: 'employee', team_id: 'team-1', ...claims };
  return `${base64Url('{"alg":"RS256","typ":"JWT"}')}.${base64Url(JSON.stringify(payload))}.signature`;
}

export function inMinutes(minutes: number): string {
  return new Date(Date.now() + minutes * 60_000).toISOString();
}

export function sessionResponse(claims: TokenClaims = {}, expiresAt = inMinutes(60)) {
  return { accessToken: makeToken(claims), tokenType: 'Bearer' as const, expiresAt };
}

export function account(overrides: Partial<Account> = {}): Account {
  return {
    id: 'user-1',
    email: 'ana@example.test',
    displayName: 'Ana Smith',
    role: 'employee',
    team: { id: 'team-1', name: 'Platform Engineering' },
    managedTeam: null,
    ...overrides,
  };
}

export function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json', 'x-correlation-id': 'corr-123' },
  });
}

export function problem(status: number, extra: Record<string, unknown> = {}): Response {
  return new Response(
    JSON.stringify({ type: 'about:blank', title: 'Problem', status, correlationId: 'corr-123', ...extra }),
    { status, headers: { 'content-type': 'application/problem+json', 'x-correlation-id': 'corr-123' } },
  );
}

/** Stubs global fetch with responses returned in order, and records each call. */
export function stubFetch(...responses: Array<Response | (() => Response)>) {
  const queue = [...responses];
  const mock = vi.fn(async (_input: RequestInfo | URL, _init?: RequestInit) => {
    const next = queue.shift();
    if (!next) {
      throw new Error('No more stubbed responses');
    }
    return typeof next === 'function' ? next() : next;
  });
  vi.stubGlobal('fetch', mock);
  return mock;
}

/** The URL and options of the n-th fetch call. */
export function call(mock: ReturnType<typeof stubFetch>, n: number): { url: string; init: RequestInit } {
  const [input, init] = mock.mock.calls[n]!;
  return { url: String(input), init: init ?? {} };
}
