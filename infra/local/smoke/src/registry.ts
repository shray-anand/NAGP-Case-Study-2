// Smoke checks register themselves here. `main.ts` loads every module in `checks/`.

export interface CheckContext {
  /** Runs one assertion and prints PASS or FAIL with its label. */
  step(label: string, fn: () => Promise<void> | void): Promise<void>;
}

export type Check = (ctx: CheckContext) => Promise<void>;

/** Every check name, in the order `all` runs them. A name with no module prints SKIP. */
export const CHECK_NAMES = ['health', 'gateway', 'db-isolation', 'api', 'correlation', 'dispatcher', 'identity', 'habits'] as const;

/**
 * Checks that run only when named, never in `all`: `signin-load` puts 50 sign-ins on the stack at
 * once, and `habits-load` 50 day-logs, which would make CI on small runners flaky
 * (specs/002-identity research R13, specs/003-habits-activity-logging research R15).
 */
export const NAMED_ONLY_CHECK_NAMES = ['signin-load', 'habits-load'] as const;

export type CheckName = (typeof CHECK_NAMES)[number] | (typeof NAMED_ONLY_CHECK_NAMES)[number];

export const registry = new Map<CheckName, Check>();

export function register(name: CheckName, check: Check): void {
  registry.set(name, check);
}
