// tp-badge's text (R4): the same English as before slice 10.

/** English text. The two states differ in their words, not just their colours. */
export const badgeMessages = Object.freeze({
  notEarned: 'Not earned yet',
  /** "Earned 3 December 2026". */
  earnedOn: (date: string): string => `Earned ${date}`,
});
