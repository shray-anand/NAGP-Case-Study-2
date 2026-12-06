// tp-habit-card's text (R4): the visibility labels, the same English as before slice 10.
import type { HabitCardVisibility } from './types';

/** English labels per visibility. */
export const habitCardMessages = Object.freeze({
  visibility: Object.freeze({ private: 'Private', 'team-shared': 'Shared with team' }) as Readonly<
    Record<HabitCardVisibility, string>
  >,
});
