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

/** A route for `stubRoutes`: a URL prefix (or a predicate) and the response to give. */
export type Route = [match: string | ((url: string, init: RequestInit) => boolean), respond: (url: string, init: RequestInit) => Response];

/**
 * Stubs global fetch by URL instead of by order, for pages that make several requests at once.
 * An unexpected request fails the test with its method and URL.
 */
export function stubRoutes(...routes: Route[]) {
  const mock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = String(input);
    const options = init ?? {};
    const route = routes.find(([match]) => (typeof match === 'string' ? url.startsWith(match) : match(url, options)));
    if (!route) {
      throw new Error(`Unexpected request ${options.method ?? 'GET'} ${url}`);
    }
    return route[1](url, options);
  });
  vi.stubGlobal('fetch', mock);
  return mock;
}

/** A request predicate: this method, and a URL starting with this prefix. */
export function method(name: string, prefix: string) {
  return (url: string, init: RequestInit) => (init.method ?? 'GET') === name && url.startsWith(prefix);
}

/** A page of items, as the list operations return it. */
export function pageOf<T>(items: T[], total = items.length, page = 1, pageSize = 20) {
  return json({ items, page, pageSize, total });
}

/** A promise the test resolves itself, for example to hold a response back. */
export function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => (resolve = r));
  return { promise, resolve };
}

/** A Habit body. */
export function habit(overrides: Record<string, unknown> = {}) {
  return {
    id: 'habit-1',
    name: 'Drink water',
    description: null as string | null,
    activityType: 'hydration',
    visibility: 'private',
    status: 'active',
    createdAt: new Date(Date.now() - 30 * 86_400_000).toISOString(),
    completedOn: null as string | null,
    archivedAt: null as string | null,
    ownedByCaller: true,
    ...overrides,
  };
}

/** An ActivityEntry body. */
export function entry(overrides: Record<string, unknown> = {}) {
  return {
    id: 'entry-1',
    habitId: 'habit-1',
    activityType: 'hydration',
    activityDate: '2026-11-28',
    status: 'done',
    previousStatus: null as string | null,
    updatedAt: new Date().toISOString(),
    ...overrides,
  };
}
