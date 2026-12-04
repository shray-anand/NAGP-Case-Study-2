// Smoke checks register themselves here. `main.ts` loads every module in `checks/`.

export interface CheckContext {
  /** Runs one assertion and prints PASS or FAIL with its label. */
  step(label: string, fn: () => Promise<void> | void): Promise<void>;
}

export type Check = (ctx: CheckContext) => Promise<void>;

/** Every check name, in the order `all` runs them. A name with no module prints SKIP. */
export const CHECK_NAMES = ['health', 'gateway', 'db-isolation', 'api', 'correlation', 'dispatcher', 'identity', 'habits', 'streaks', 'challenges', 'insights'] as const;

/**
 * Checks that run only when named, never in `all`: `signin-load` puts 50 sign-ins on the stack at
 * once, `habits-load` 50 day-logs, `streaks-load` 10 day-logs followed through the pipeline,
 * `challenges-load` 10 members' logs followed to their progress, badges and standings and
 * `insights-load` 10 members' logs followed to their own and their team's analytics, which would
 * make CI on small runners flaky (specs/002-identity research R13, specs/003-habits-activity-logging
 * research R15, specs/004-event-pipeline-streaks research R14, specs/005-challenges-leaderboards-badges
 * research R14, specs/006-insights-manager-view research R12).
 */
export const NAMED_ONLY_CHECK_NAMES = ['signin-load', 'habits-load', 'streaks-load', 'challenges-load', 'insights-load'] as const;

export type CheckName = (typeof CHECK_NAMES)[number] | (typeof NAMED_ONLY_CHECK_NAMES)[number];

export const registry = new Map<CheckName, Check>();

export function register(name: CheckName, check: Check): void {
  registry.set(name, check);
}
