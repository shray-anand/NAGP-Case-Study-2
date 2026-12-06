// tp-leaderboard's text (R4): the same English as before slice 10. `caption` defaults from here.

/** English text. */
export const leaderboardMessages = Object.freeze({
  caption: 'Team standings',
  columns: Object.freeze(['Rank', 'Team', 'Complete', 'Days', 'Participants']),
  yourTeam: 'Your team',
  notEnough: 'Not enough participants yet',
  loading: 'Loading standings…',
  unavailable: 'Standings temporarily unavailable',
  empty: 'No team has joined yet. Be the first.',
  startsSoon: 'Starts soon',
  final: 'Final results',
  provisional: 'Provisional: late days can still be logged',
  /** "Provisional until 10 January 2027: late days can still be logged". */
  provisionalUntil: (date: string): string => `Provisional until ${date}: late days can still be logged`,
  /** "33%". */
  percent: (value: number): string => `${value}%`,
  /** "1 day", "4 days". */
  days: (count: number): string => (count === 1 ? '1 day' : `${count} days`),
  /** "1 participant", "3 participants". */
  participants: (count: number): string => (count === 1 ? '1 participant' : `${count} participants`),
});
