// The challenge pages' fixed values: the list filters' statuses and defaults (specs/005 data-model.md
// section 18, FR-025), the list's page size and re-read pause, and the progress watch's timing
// (specs/005 research R15).
import type { ChallengeStatus } from '#lib/api/types.ts';

export { WATCH_INTERVAL_MS, WATCH_TIMEOUT_MS } from '#lib/core/constants.ts';

/** The challenge statuses, in filter order, and the list's default: active and upcoming. */
export const CHALLENGE_STATUSES: readonly ChallengeStatus[] = ['upcoming', 'active', 'ended'];
export const DEFAULT_CHALLENGE_STATUSES: readonly ChallengeStatus[] = ['active', 'upcoming'];

/** The challenge list's page size. */
export const CHALLENGE_PAGE_SIZE = 20;
