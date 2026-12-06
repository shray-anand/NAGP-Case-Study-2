// Types shared by the app's tests (conventions rule 3).
import type { Mock } from 'vitest';

/** One literal the token scan found (rule 7). */
export interface StyleFinding {
  file: string;
  declaration: string;
  problem: string;
}

/** One stylesheet or style fragment to scan, and the file it came from. */
export interface StyleSource {
  file: string;
  css: string;
}

/** One lint-rules fixture: where it would live, its text, and the rule it breaks, or null for none. */
export interface LintFixture {
  name: string;
  filePath: string;
  code: string;
  ruleId: string | null;
}

/** One duplication the no-duplicates scan forbids: what it looks for, and where it may appear. */
export interface DuplicateRule {
  name: string;
  pattern: RegExp;
  allowedIn: readonly string[];
}

/** One forbidden use the no-duplicates scan found. */
export interface DuplicateFinding {
  rule: string;
  file: string;
}

/** The TeamPulse claims a test token can carry. */
export interface TokenClaims {
  sub?: string;
  role?: string;
  team_id?: string;
  managed_team_id?: string;
}

/** A sign-in or registration response body. */
export interface SessionBody {
  accessToken: string;
  tokenType: 'Bearer';
  expiresAt: string;
}

/** The stubbed fetch: its calls are the requests the page made. */
export type FetchMock = Mock<(input: RequestInfo | URL, init?: RequestInit) => Promise<Response>>;

/** Which requests a route answers: a URL prefix, or a predicate on the URL and options. */
export type RouteMatch = string | ((url: string, init: RequestInit) => boolean);

/** A route for `stubRoutes`: what it matches and the response to give. */
export type Route = [match: RouteMatch, respond: (url: string, init: RequestInit) => Response];

/** A promise the test resolves itself. */
export interface Deferred<T> {
  promise: Promise<T>;
  resolve: (value: T) => void;
}

/** A Habit response body; overrides may add or replace any field. */
export interface HabitBody {
  id: string;
  name: string;
  description: string | null;
  activityType: string;
  visibility: string;
  status: string;
  createdAt: string;
  completedOn: string | null;
  archivedAt: string | null;
  ownedByCaller: boolean;
  [field: string]: unknown;
}

/** An ActivityEntry response body; overrides may add or replace any field. */
export interface EntryBody {
  id: string;
  habitId: string;
  activityType: string;
  activityDate: string;
  status: string;
  previousStatus: string | null;
  updatedAt: string;
  [field: string]: unknown;
}

/** A tp-trend-chart stand-in as page tests read it: its series property. */
export type ChartElement = HTMLElement & {
  series: Array<{ id: string; points: Array<{ date: string; value: number | null; withheld?: boolean }> }>;
};
