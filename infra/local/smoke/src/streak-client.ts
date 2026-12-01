// Streak reads through the gateway (contracts/openapi/tracking.yaml getStreak), shared by the streak
// checks.
import { expect, expectEqual, sleep } from './assert.ts';
import { TRACKING_URL, api } from './habit-client.ts';

export interface StreakValues {
  currentStreak: number;
  longestStreak: number;
}

/** Reads one habit's streak for the member's `today`. */
export async function readStreak(token: string, habitId: string, today: string): Promise<StreakValues> {
  const response = await api('GET', `${TRACKING_URL}/habits/${habitId}/streak?${new URLSearchParams({ today })}`, { token });
  expectEqual(response.status, 200, 'getStreak status');
  const body = (await response.json()) as Record<string, unknown>;
  expectEqual(Object.keys(body).sort().join(','), 'currentStreak,habitId,longestStreak', 'Streak fields');
  expectEqual(body.habitId, habitId, 'habitId');
  return { currentStreak: body.currentStreak as number, longestStreak: body.longestStreak as number };
}

/**
 * Waits up to `timeoutMs` for the streak to read `expected`: streaks are computed asynchronously, so a
 * read can trail a log by a moment (FR-024, SC-001).
 */
export async function waitForStreak(token: string, habitId: string, today: string, expected: StreakValues, timeoutMs = 10_000): Promise<void> {
  const deadline = Date.now() + timeoutMs;
  let last: StreakValues | undefined;
  for (;;) {
    last = await readStreak(token, habitId, today);
    if (last.currentStreak === expected.currentStreak && last.longestStreak === expected.longestStreak) {
      return;
    }
    expect(
      Date.now() < deadline,
      `streak stayed ${JSON.stringify(last)} instead of ${JSON.stringify(expected)} for ${timeoutMs / 1000} s`,
    );
    await sleep(250);
  }
}

/** `YYYY-MM-DD` `days` after `date`. */
export function addDays(date: string, days: number): string {
  const d = new Date(`${date}T00:00:00Z`);
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}
