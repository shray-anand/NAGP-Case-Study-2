// tp-streak's states (specs/004 contracts/ui-components.md).
import type { StreakState } from './types';

/** The states the component knows; anything else renders as ready. */
export const STREAK_STATES: readonly StreakState[] = ['ready', 'loading', 'unavailable'];

/** The separator between the current and the best streak, hidden from assistive technology. */
export const SEPARATOR = '·';
