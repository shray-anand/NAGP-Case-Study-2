// tp-progress-card's text (R4): the same English as before slice 10.

/** English text. */
export const progressCardMessages = Object.freeze({
  loading: 'Loading…',
  unavailable: 'Temporarily unavailable',
  /** The ring's name: "January Move: 4 of 15 days". */
  ringLabel: (heading: string, text: string): string => `${heading}: ${text}`,
});
