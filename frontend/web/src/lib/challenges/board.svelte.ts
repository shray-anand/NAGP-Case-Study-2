// The dashboard's joined challenges (specs/005 data-model.md section 18): the member's active
// joined challenges, each with their own progress and their team's standing. A failure marks only
// the section, or one card, unavailable (FR-029). A log re-reads the progress of the challenges of
// its activity type until it changes, then the leaderboard once (FR-027).
import { SvelteMap } from 'svelte/reactivity';
import { challengeApi } from '#lib/api/challenge.ts';
import { MAX_PAGE_SIZE } from '#lib/api/constants.ts';
import type { ActivityType, Challenge, TeamRef } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { challengeMessages } from '#lib/messages/challenges.ts';
import { identityApi } from '#lib/api/identity.ts';
import { leaderboardRows } from './leaderboard.ts';
import type { ChallengeCard } from './types.ts';
import { noProgress, watchProgress } from './watch.ts';

/** The joined challenges' cards, with one progress watch per challenge. */
export class ChallengeBoard {
  readonly area = new Area<ChallengeCard[]>();

  readonly #today: string;
  /** Every team's name, read once for the standings. */
  #teams: Promise<TeamRef[]> | null = null;
  readonly #watches = new SvelteMap<string, AbortController>();

  constructor(today: string) {
    this.#today = today;
  }

  /** Reads the joined active challenges, then each card's progress and standing. */
  async load(): Promise<void> {
    const list = (): Promise<ChallengeCard[]> =>
      challengeApi
        .list({ today: this.#today, status: ['active'], joined: true, pageSize: MAX_PAGE_SIZE })
        .then((page) => page.items.map((challenge) => this.#card(challenge)));
    await this.area.run(list, (cards) => cards.length === 0);
    await Promise.all((this.area.value ?? []).map((card) => Promise.all([this.#progress(card), this.#standing(card)])));
  }

  /** Watches the progress of every challenge of `activityType`, after a log of it. */
  logged(activityType: ActivityType): void {
    for (const card of this.area.value ?? []) {
      if (card.challenge.activityType === activityType) {
        void this.#refresh(card);
      }
    }
  }

  /** The card's own-team line, or why it is missing. */
  standingLine(card: ChallengeCard, teamId: string | null): string {
    if (card.standing.state === 'unavailable') {
      return challengeMessages.standingUnavailable;
    }
    return (card.standing.value && challengeMessages.ownTeamLine(card.standing.value, teamId)) ?? '';
  }

  /** Stops every watch. */
  dispose(): void {
    for (const watch of this.#watches.values()) {
      watch.abort();
    }
    this.#watches.clear();
  }

  /** A new card whose progress and standing are still loading. */
  #card(challenge: Challenge): ChallengeCard {
    return { challenge, progress: new Area(), standing: new Area() };
  }

  #progress(card: ChallengeCard): Promise<void> {
    return card.progress.run(() => challengeApi.getProgress(card.challenge.id));
  }

  #standing(card: ChallengeCard): Promise<void> {
    this.#teams ??= identityApi.allTeams().catch(() => []);
    const teams = this.#teams;
    return card.standing.run(async () => {
      const [leaderboard, names] = await Promise.all([
        challengeApi.getLeaderboard(card.challenge.id, this.#today),
        teams,
      ]);
      return leaderboardRows(leaderboard, names);
    });
  }

  async #refresh(card: ChallengeCard): Promise<void> {
    if (card.progress.state !== 'ready') {
      return;
    }
    const id = card.challenge.id;
    this.#watches.get(id)?.abort();
    const watch = new AbortController();
    this.#watches.set(id, watch);
    const previous = $state.snapshot(card.progress.value) ?? noProgress(id);
    const next = await watchProgress(id, previous, { signal: watch.signal });
    if (watch.signal.aborted) {
      return;
    }
    this.#watches.delete(id);
    if (next.countedDays !== previous.countedDays || next.percentComplete !== previous.percentComplete) {
      card.progress.replace(next);
      void this.#standing(card);
    }
  }
}
