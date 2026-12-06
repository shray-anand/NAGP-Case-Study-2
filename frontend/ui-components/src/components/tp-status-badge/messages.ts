// tp-status-badge's default text (R4): the app may replace it through `label`.
import type { BadgeStatus } from './types';

/** English defaults, one per status. The text always shows, so colour is never the only signal. */
export const statusBadgeMessages: Readonly<Record<BadgeStatus, string>> = Object.freeze({
  done: 'Done',
  missed: 'Missed',
  unlogged: 'Not logged',
  active: 'Active',
  completed: 'Completed',
  archived: 'Archived',
});
