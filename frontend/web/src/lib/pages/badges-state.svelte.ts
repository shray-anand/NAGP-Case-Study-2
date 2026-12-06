// The member's badge collection (specs/005 US4, FR-024, data-model.md section 18): every badge,
// earned first, each group in catalog order. Only the caller's own badges: the service reads them
// by the token's sub.
import { challengeApi } from '#lib/api/challenge.ts';
import type { Badge } from '#lib/api/types.ts';
import { Area } from '#lib/core/area.svelte.ts';
import { challengeMessages as m } from '#lib/messages/challenges.ts';

/** The badge page's one area. */
export class BadgesState {
  readonly badges = new Area<Badge[]>();

  /** The badges earned so far, in catalog order. */
  get earned(): Badge[] {
    return (this.badges.value ?? []).filter((badge) => badge.earnedOn !== null);
  }

  /** Every badge, earned first, each group keeping the catalog's order. */
  get ordered(): Badge[] {
    const all = this.badges.value ?? [];
    return [...this.earned, ...all.filter((badge) => badge.earnedOn === null)];
  }

  /** Reads the collection; any failure reads as "temporarily unavailable". */
  load(): Promise<void> {
    return this.badges.run(
      async () => (await challengeApi.getBadges()).badges,
      (badges) => badges.length === 0,
      () => m.badgesUnavailable,
    );
  }
}
