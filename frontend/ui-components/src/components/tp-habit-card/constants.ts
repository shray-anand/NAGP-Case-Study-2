// tp-habit-card's defaults and markup (specs/003 contracts/ui-components.md).
import type { HabitCardStatus, HabitCardVisibility } from './types';

/** A habit is private unless shared. */
export const DEFAULT_VISIBILITY: HabitCardVisibility = 'private';

/** A habit is active unless completed or archived. */
export const DEFAULT_STATUS: HabitCardStatus = 'active';

/** The slot that takes a tp-streak. */
export const STREAK_SLOT = 'streak';

/** The separator between the activity type and the visibility, hidden from assistive technology. */
export const SEPARATOR = '·';
