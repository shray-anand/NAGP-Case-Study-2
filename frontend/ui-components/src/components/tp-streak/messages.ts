// tp-streak's text (R4): the same English as before slice 10.

/** English text. */
export const streakMessages = Object.freeze({
  loading: 'Checking streak…',
  unavailable: 'Streak temporarily unavailable',
  none: 'No streak yet',
  lapsed: 'No current streak',
  /** "3-day streak". */
  current: (days: number): string => `${days}-day streak`,
  /** "Best: 1 day", "Best: 5 days". */
  best: (days: number): string => `Best: ${days === 1 ? '1 day' : `${days} days`}`,
});
