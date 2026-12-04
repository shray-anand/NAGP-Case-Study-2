// Challenge helpers for the challenge page and the dashboard (specs/005-challenges-leaderboards-badges
// contracts/web-routes.md "Helpers", data-model.md section 18, research R15). Progress is computed
// asynchronously from joins and logged days, so it can trail them by a few seconds: watchProgress
// re-reads until it changes, for a bounded time, like watchStreak.
import { challengeApi, type Leaderboard, type Progress } from './api/client.ts';
import type { TeamRef } from './teams.ts';

/** How often a watch re-reads, and how long it keeps trying. */
export const WATCH_INTERVAL_MS = 1000;
export const WATCH_TIMEOUT_MS = 10_000;

/** What tp-leaderboard shows per team: the service's standing plus the team's name. */
export interface LeaderboardRow {
  teamId: string;
  teamName: string;
  ranked: boolean;
  rank: number | null;
  percentComplete: number | null;
  score: number | null;
  participants: number | null;
}

/** Options for watchProgress. */
export interface WatchProgressOptions {
  /** Time between readings. Default 1000 ms. */
  intervalMs?: number;
  /** When to give up and resolve with the last reading. Default 10 000 ms. */
  timeoutMs?: number;
  /** Stops the watch at once; it then resolves with `previous`. */
  signal?: AbortSignal;
}

/** The progress of a challenge the caller hasn't joined, or whose join isn't processed yet. */
export function noProgress(challengeId: string): Progress {
  return { challengeId, countedDays: 0, percentComplete: 0 };
}

/**
 * Re-reads the caller's progress in one challenge every `intervalMs` until `countedDays` or
 * `percentComplete` differs from `previous`, and resolves with that reading. After `timeoutMs` it
 * resolves with the last successful reading (or `previous` if none succeeded). A failed reading is
 * skipped. When `signal` aborts, it stops at once and resolves with `previous`. It never rejects.
 */
export function watchProgress(challengeId: string, previous: Progress, options: WatchProgressOptions = {}): Promise<Progress> {
  const { intervalMs = WATCH_INTERVAL_MS, timeoutMs = WATCH_TIMEOUT_MS, signal } = options;

  return new Promise<Progress>((resolve) => {
    if (signal?.aborted) {
      resolve(previous);
      return;
    }

    let last = previous;
    let finished = false;
    let next: ReturnType<typeof setTimeout> | undefined;

    const finish = (value: Progress) => {
      if (finished) {
        return;
      }
      finished = true;
      clearTimeout(next);
      clearTimeout(deadline);
      signal?.removeEventListener('abort', onAbort);
      resolve(value);
    };
    const onAbort = () => finish(previous);

    const read = async () => {
      try {
        const reading = await challengeApi.getProgress(challengeId);
        if (finished) {
          return;
        }
        if (reading.countedDays !== previous.countedDays || reading.percentComplete !== previous.percentComplete) {
          finish(reading);
          return;
        }
        last = reading;
      } catch {
        // Skipped: the shown value stays, and the next reading may succeed.
      }
      if (!finished) {
        next = setTimeout(() => void read(), intervalMs);
      }
    };

    const deadline = setTimeout(() => finish(last), timeoutMs);
    signal?.addEventListener('abort', onAbort, { once: true });
    next = setTimeout(() => void read(), intervalMs);
  });
}

/** The leaderboard's teams in the service's order, each with its name, or "Unknown team". */
export function leaderboardRows(leaderboard: Leaderboard, teams: readonly TeamRef[]): LeaderboardRow[] {
  const names = new Map(teams.map((team) => [team.id, team.name]));
  return leaderboard.teams.map((standing) => ({
    teamId: standing.teamId,
    teamName: names.get(standing.teamId) ?? 'Unknown team',
    ranked: standing.ranked,
    rank: standing.rank ?? null,
    percentComplete: standing.percentComplete ?? null,
    score: standing.score ?? null,
    participants: standing.participants ?? null,
  }));
}

/** "1 day", "4 days". */
export function dayCount(count: number): string {
  return count === 1 ? '1 day' : `${count} days`;
}

/** The progress card's main line, for example "1 of 2 days". */
export function progressText(progress: Progress, target: number): string {
  return `${progress.countedDays} of ${dayCount(target)}`;
}

/** The dashboard card's own-team line from the leaderboard, or null when the team isn't on it yet. */
export function ownTeamLine(rows: readonly LeaderboardRow[], teamId: string | null): string | null {
  const own = rows.find((row) => row.teamId === teamId);
  if (!own) {
    return null;
  }
  if (!own.ranked) {
    return 'Your team: not enough participants yet';
  }
  return `Your team: rank ${own.rank} of ${rows.filter((row) => row.ranked).length}, ${own.percentComplete}%`;
}
