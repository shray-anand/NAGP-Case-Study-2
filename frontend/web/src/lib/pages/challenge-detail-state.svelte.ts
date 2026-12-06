// One challenge's page state (contracts/app-structure.md; specs/005 US2, US3, data-model.md section
// 18): the details, joining, the no-habit hint, the member's own progress and the leaderboard, each
// failing apart (FR-029). After a join the progress is watched until it changes (FR-027, R15).
import { challengeApi } from '#lib/api/challenge.ts';
import type { Challenge, Progress } from '#lib/api/types.ts';
import { leaderboardRows } from '#lib/challenges/leaderboard.ts';
import type { LeaderboardView } from '#lib/challenges/types.ts';
import { noProgress, watchProgress } from '#lib/challenges/watch.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { HTTP_STATUS } from '#lib/core/constants.ts';
import { localToday } from '#lib/core/dates.ts';
import { hasStatus, toMessage } from '#lib/core/errors.ts';
import { allOwnHabits } from '#lib/habits/load.ts';
import { challengeMessages as m } from '#lib/messages/challenges.ts';
import { identityApi } from '#lib/api/identity.ts';
import type { TeamRef } from '#lib/api/types.ts';

/** A challenge, its join and its figures. */
export class ChallengeDetailState {
  readonly today: string;
  readonly challengeId: string;
  readonly challenge = new Area<Challenge>();
  /** The challenge doesn't exist or was deleted, before or during a join. */
  notFound = $state(false);
  readonly progress = new Area<Progress>();
  readonly leaderboard = new Area<LeaderboardView>();
  joining = $state(false);
  /** Why the last join failed, or null. */
  joinMessage = $state<string | null>(null);
  /** Whether the member has an active habit of the challenge's type; null until known. */
  hasHabitOfType = $state<boolean | null>(null);

  #watch: AbortController | null = null;
  #teams: Promise<TeamRef[]> | null = null;

  constructor(challengeId: string, today: string = localToday()) {
    this.challengeId = challengeId;
    this.today = today;
  }

  /** The progress card's second line: what is left, or that the target is reached. */
  get progressDetail(): string {
    const challenge = this.challenge.value;
    const progress = this.progress.value;
    if (!challenge || !progress) {
      return '';
    }
    const left = challenge.target - progress.countedDays;
    return left <= 0 ? m.targetReached : m.toGo(left);
  }

  /** Reads the challenge, then its leaderboard, the hint and, once joined, the progress. */
  async load(): Promise<void> {
    const describe = (error: unknown): string => {
      this.notFound = hasStatus(error, HTTP_STATUS.notFound);
      return toMessage(error);
    };
    await this.challenge.run(() => challengeApi.get(this.challengeId, this.today), undefined, describe);
    const challenge = this.challenge.value;
    if (this.challenge.state !== 'ready' || !challenge) {
      return;
    }
    await Promise.all([
      this.#loadLeaderboard(),
      this.#loadHint(challenge),
      challenge.joined ? this.progress.run(() => challengeApi.getProgress(this.challengeId)) : null,
    ]);
  }

  /** Joins; the result shows only once the service confirms it. Then the progress is watched. */
  async join(): Promise<void> {
    const current = this.challenge.value;
    if (!current || this.joining) {
      return;
    }
    this.joining = true;
    this.joinMessage = null;
    try {
      await challengeApi.join(current.id, this.today);
      this.challenge.replace({ ...current, joined: true, canJoin: false });
      await this.progress.run(() => challengeApi.getProgress(current.id));
      void this.#watchProgress();
    } catch (error) {
      if (hasStatus(error, HTTP_STATUS.conflict)) {
        this.challenge.replace({ ...current, canJoin: false });
        this.joinMessage = error.detail;
      } else if (hasStatus(error, HTTP_STATUS.notFound)) {
        this.notFound = true;
      } else {
        this.joinMessage = toMessage(error);
      }
    } finally {
      this.joining = false;
    }
  }

  /** Stops the progress watch, on leaving the page. */
  dispose(): void {
    this.#watch?.abort();
    this.#watch = null;
  }

  /** Reads the standings and names each team; a missing team list leaves "Unknown team". */
  #loadLeaderboard(): Promise<void> {
    this.#teams ??= identityApi.allTeams().catch(() => []);
    const teams = this.#teams;
    return this.leaderboard.run(async () => {
      const [board, list] = await Promise.all([challengeApi.getLeaderboard(this.challengeId, this.today), teams]);
      return { board, rows: leaderboardRows(board, list) };
    });
  }

  /** Whether any active habit counts toward the challenge. Only a suggestion: a failure shows none. */
  async #loadHint(challenge: Challenge): Promise<void> {
    try {
      const habits = await allOwnHabits(['active']);
      this.hasHabitOfType = habits.some((habit) => habit.activityType === challenge.activityType);
    } catch {
      this.hasHabitOfType = null;
    }
  }

  /** Re-reads the progress until it changes, then the leaderboard once (research R15). */
  async #watchProgress(): Promise<void> {
    this.dispose();
    const watch = new AbortController();
    this.#watch = watch;
    const previous = this.progress.value ?? noProgress(this.challengeId);
    const next = await watchProgress(this.challengeId, previous, { signal: watch.signal });
    if (watch.signal.aborted) {
      return;
    }
    this.#watch = null;
    if (next.countedDays !== previous.countedDays || next.percentComplete !== previous.percentComplete) {
      this.progress.replace(next);
      void this.#loadLeaderboard();
    }
  }
}
