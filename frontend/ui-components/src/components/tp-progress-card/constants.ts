// tp-progress-card's states and range (specs/005 contracts/ui-components.md).
import type { ProgressCardState } from './types';

/** The states the card knows; anything else renders as ready. */
export const CARD_STATES: readonly ProgressCardState[] = ['ready', 'loading', 'unavailable'];

/** The ring's range. */
export const MIN_VALUE = 0;
export const MAX_VALUE = 100;
