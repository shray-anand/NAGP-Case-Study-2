// Shared test helpers: unsigned tokens with TeamPulse claims, and fetch responses.
import { vi } from 'vitest';
import type { Account } from '#lib/api/types.ts';
import {
  DEFAULT_PAGE_SIZE,
  HABIT_AGE_DAYS,
  MS_PER_DAY,
  MS_PER_MINUTE,
  OK_STATUS,
  SESSION_MINUTES,
} from './constants.ts';
import type { Deferred, EntryBody, FetchMock, HabitBody, Route, SessionBody, TokenClaims } from './types.ts';

export type { Route, TokenClaims } from './types.ts';

/** `text` in base64url, as a JWT segment. */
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

/** The time `minutes` from now, as an ISO timestamp. */
export function inMinutes(minutes: number): string {
  return new Date(Date.now() + minutes * MS_PER_MINUTE).toISOString();
}

/** A session response whose token carries `claims`. */
export function sessionResponse(claims: TokenClaims = {}, expiresAt = inMinutes(SESSION_MINUTES)): SessionBody {
  return { accessToken: makeToken(claims), tokenType: 'Bearer' as const, expiresAt };
}

/** An Account body. */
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

/** A JSON response. */
export function json(body: unknown, status = OK_STATUS): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'content-type': 'application/json', 'x-correlation-id': 'corr-123' },
  });
}

/** An RFC 9457 problem response. */
export function problem(status: number, extra: Record<string, unknown> = {}): Response {
  return new Response(
    JSON.stringify({ type: 'about:blank', title: 'Problem', status, correlationId: 'corr-123', ...extra }),
    { status, headers: { 'content-type': 'application/problem+json', 'x-correlation-id': 'corr-123' } },
  );
}

/** Stubs global fetch with responses returned in order, and records each call. */
export function stubFetch(...responses: Array<Response | (() => Response)>): FetchMock {
  const queue = [...responses];
  const mock: FetchMock = vi.fn(async () => {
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
export function call(mock: FetchMock, n: number): { url: string; init: RequestInit } {
  const [input, init] = mock.mock.calls[n]!;
  return { url: String(input), init: init ?? {} };
}

/**
 * Stubs global fetch by URL instead of by order, for pages that make several requests at once.
 * An unexpected request fails the test with its method and URL.
 */
export function stubRoutes(...routes: Route[]): FetchMock {
  const mock: FetchMock = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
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
export function method(name: string, prefix: string): (url: string, init: RequestInit) => boolean {
  return (url: string, init: RequestInit) => (init.method ?? 'GET') === name && url.startsWith(prefix);
}

/** A page of items, as the list operations return it. */
export function pageOf<T>(items: T[], total = items.length, page = 1, pageSize = DEFAULT_PAGE_SIZE): Response {
  return json({ items, page, pageSize, total });
}

/** A promise the test resolves itself, for example to hold a response back. */
export function deferred<T>(): Deferred<T> {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => (resolve = r));
  return { promise, resolve };
}

/** A Habit body. */
export function habit(overrides: Record<string, unknown> = {}): HabitBody {
  return {
    id: 'habit-1',
    name: 'Drink water',
    description: null as string | null,
    activityType: 'hydration',
    visibility: 'private',
    status: 'active',
    createdAt: new Date(Date.now() - HABIT_AGE_DAYS * MS_PER_DAY).toISOString(),
    completedOn: null as string | null,
    archivedAt: null as string | null,
    ownedByCaller: true,
    ...overrides,
  };
}

/** An ActivityEntry body. */
export function entry(overrides: Record<string, unknown> = {}): EntryBody {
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
