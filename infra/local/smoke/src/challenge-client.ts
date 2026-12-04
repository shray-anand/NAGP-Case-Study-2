// Challenge calls through the gateway (contracts/openapi/challenge.yaml), shared by the challenge
// checks (specs/005-challenges-leaderboards-badges tasks T030). Every call returns its status, its body
// and the X-Correlation-ID the service answered with.
import { GATEWAY_URL, expect, expectEqual, sleep } from './assert.ts';
import { call, findTeam } from './identity-client.ts';

export const CHALLENGES_URL = `${GATEWAY_URL}/api/challenges`;

export interface CallResult<T = Record<string, unknown>> {
  status: number;
  body: T;
  correlationId: string | null;
}

export interface Challenge {
  id: string;
  name: string;
  description: string | null;
  activityType: string;
  startDate: string;
  endDate: string;
  target: number;
  status: 'upcoming' | 'active' | 'ended';
  lastDayToJoin: string;
  joined: boolean;
  canJoin: boolean;
}

export interface Progress {
  challengeId: string;
  countedDays: number;
  percentComplete: number;
}

export interface TeamStanding {
  teamId: string;
  ranked: boolean;
  rank: number | null;
  percentComplete: number | null;
  score: number | null;
  participants: number | null;
}

export interface Leaderboard {
  challengeId: string;
  results: string;
  finalOn: string;
  teams: TeamStanding[];
}

export interface Badge {
  badgeId: string;
  name: string;
  description: string;
  earnedOn: string | null;
}

/** Sends one request with a bearer token, and a correlation ID when given. */
async function send<T>(
  method: 'GET' | 'POST' | 'PUT' | 'DELETE',
  url: string,
  token: string,
  options: { body?: unknown; correlationId?: string; timeoutMs?: number } = {},
): Promise<CallResult<T>> {
  const headers: Record<string, string> = { Accept: 'application/json', Authorization: `Bearer ${token}` };
  if (options.body !== undefined) {
    headers['Content-Type'] = 'application/json';
  }
  if (options.correlationId) {
    headers['X-Correlation-ID'] = options.correlationId;
  }
  const response = await fetch(url, {
    method,
    headers,
    body: options.body === undefined ? undefined : JSON.stringify(options.body),
    signal: AbortSignal.timeout(options.timeoutMs ?? 10_000),
  });
  const text = await response.text();
  return {
    status: response.status,
    body: (text === '' ? undefined : JSON.parse(text)) as T,
    correlationId: response.headers.get('x-correlation-id'),
  };
}

const query = (params: Record<string, string | readonly string[] | undefined>): string => {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    for (const item of typeof value === 'string' ? [value] : (value ?? [])) {
      search.append(key, item);
    }
  }
  return search.toString();
};

export const challengeApi = {
  create(token: string, today: string, body: Record<string, unknown>, correlationId?: string) {
    return send<Challenge & Record<string, unknown>>('POST', `${CHALLENGES_URL}?${query({ today })}`, token, { body, correlationId });
  },
  list(token: string, params: Record<string, string | readonly string[] | undefined>, timeoutMs?: number) {
    return send<{ items: Challenge[]; page: number; pageSize: number; total: number }>(
      'GET',
      `${CHALLENGES_URL}?${query(params)}`,
      token,
      { timeoutMs },
    );
  },
  get(token: string, challengeId: string, today: string) {
    return send<Challenge>('GET', `${CHALLENGES_URL}/${challengeId}?${query({ today })}`, token);
  },
  remove(token: string, challengeId: string) {
    return send<Record<string, unknown> | undefined>('DELETE', `${CHALLENGES_URL}/${challengeId}`, token);
  },
  join(token: string, challengeId: string, today: string, correlationId?: string) {
    return send<{ challengeId: string; joinedOn: string }>('PUT', `${CHALLENGES_URL}/${challengeId}/enrollment?${query({ today })}`, token, {
      correlationId,
      timeoutMs: 30_000,
    });
  },
  progress(token: string, challengeId: string) {
    return send<Progress>('GET', `${CHALLENGES_URL}/${challengeId}/progress`, token);
  },
  leaderboard(token: string, challengeId: string, today: string) {
    return send<Leaderboard>('GET', `${CHALLENGES_URL}/${challengeId}/leaderboard?${query({ today })}`, token);
  },
  badges(token: string) {
    return send<{ badges: Badge[] }>('GET', `${CHALLENGES_URL}/badges`, token);
  },
};

/** A team's ID by name, creating it as the administrator when it doesn't exist yet. */
export async function ensureTeam(adminToken: string, name: string): Promise<string> {
  const created = await call('POST', '/admin/teams', { token: adminToken, body: { name } });
  expect(created.status === 201 || created.status === 409, `create team "${name}": expected 201 or 409, got ${created.status}`);
  for (let page = 1; ; page++) {
    const response = await call('GET', `/teams?page=${page}&pageSize=100`);
    expectEqual(response.status, 200, 'GET /teams status');
    const body = (await response.json()) as { items: Array<{ id: string; name: string }>; total: number };
    const team = body.items.find((t) => t.name === name);
    if (team) {
      return team.id;
    }
    expect(body.items.length > 0 && page * 100 < body.total, `"${name}" is not in GET /api/identity/teams`);
  }
}

/** Re-reads with `read` every `intervalMs` until `done` holds, or fails after `timeoutMs`. */
export async function waitUntil<T>(
  read: () => Promise<T>,
  done: (value: T) => boolean,
  what: string,
  timeoutMs = 10_000,
  intervalMs = 250,
): Promise<T> {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const value = await read();
    if (done(value)) {
      return value;
    }
    expect(Date.now() < deadline, `${what} not reached within ${timeoutMs / 1000} s; last: ${JSON.stringify(value)}`);
    await sleep(intervalMs);
  }
}

export { findTeam };
