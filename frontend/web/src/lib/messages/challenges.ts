// The challenge pages' text (FR-007, FR-022): progress, standings and the dashboard's card lines.
// Sentence case, active voice; a value that needs data is a function.
import type { Progress } from '#lib/api/types.ts';
import type { LeaderboardRow } from '#lib/challenges/types.ts';

/** "1 day", "4 days". */
function dayCount(count: number): string {
  return count === 1 ? '1 day' : `${count} days`;
}

/** The progress card's main line, for example "1 of 2 days". */
function progressText(progress: Progress, target: number): string {
  return `${progress.countedDays} of ${dayCount(target)}`;
}

/** The dashboard card's own-team line from the leaderboard, or null when the team isn't on it yet. */
function ownTeamLine(rows: readonly LeaderboardRow[], teamId: string | null): string | null {
  const own = rows.find((row) => row.teamId === teamId);
  if (!own) {
    return null;
  }
  if (!own.ranked) {
    return 'Your team: not enough participants yet';
  }
  return `Your team: rank ${own.rank} of ${rows.filter((row) => row.ranked).length}, ${own.percentComplete}%`;
}

/** Text for challenges. */
export const challengeMessages = Object.freeze({
  unknownTeam: 'Unknown team',
  heading: 'Challenges',
  yourChallenges: 'Your challenges',
  loading: 'Loading challenges…',
  unavailable: 'Challenges temporarily unavailable',
  standingUnavailable: 'Team standing temporarily unavailable',
  noneJoined: "You haven't joined a challenge yet.",
  findChallenge: 'Find a challenge',
  intro: 'Join a challenge with your team. Days you mark as done on habits of its activity type count toward it.',
  badges: 'Badges',
  filterChallenges: 'Filter challenges',
  status: 'Status',
  statusLabels: Object.freeze({ upcoming: 'Upcoming', active: 'Active', ended: 'Ended', joined: 'Joined' }),
  activityType: 'Activity type',
  allTypes: 'All types',
  from: 'From',
  to: 'To',
  rangeError: 'End on or after the start date.',
  noMatches: 'No challenges match these filters.',
  dates: 'Dates',
  /** "2026-12-01 to 2026-12-30". */
  dateRange: (start: string, end: string): string => `${start} to ${end}`,
  target: 'Target',
  lastDayToJoin: 'Last day to join',
  challengePages: 'Challenge pages',
  challenge: 'Challenge',
  /** The page title: "January Move · Challenges". */
  detailTitle: (name: string): string => `${name} · Challenges`,
  notFoundTitle: 'Challenge not found',
  notFound: "This challenge doesn't exist or has been deleted.",
  seeAll: 'See all challenges',
  /** "2 days marked as done". */
  targetDone: (target: number): string => `${dayCount(target)} marked as done`,
  takingPartLabel: 'Taking part',
  takingPart: "You're taking part",
  join: 'Join challenge',
  joining: 'Joining…',
  joinClosed: 'The target can no longer be reached in the days left.',
  noHabitHint: 'No habit of yours counts toward this yet.',
  /** "Create an exercise habit", from the type's label. */
  createHabitOf: (typeLabel: string): string => {
    const label = typeLabel.toLowerCase();
    return `Create ${/^[aeiou]/.test(label) ? 'an' : 'a'} ${label} habit`;
  },
  yourProgress: 'Your progress',
  targetReached: 'Target reached',
  /** "1 day to go". */
  toGo: (left: number): string => `${dayCount(left)} to go`,
  standings: 'Team standings',
  badgesTitle: 'Your badges',
  badgesPageTitle: 'Badges · Challenges',
  badgesLoading: 'Loading badges…',
  badgesUnavailable: 'Badges temporarily unavailable',
  /** "You have earned 2 of 5 badges." */
  badgesEarned: (earned: number, total: number): string => `You have earned ${earned} of ${total} badges.`,
  badgesPrivate: 'Badges are yours alone: nobody else can see them.',
  noBadges: 'No badges to show yet.',
  /** "Page 2 of 3 · 45 challenges". */
  pageOf: (page: number, last: number, total: number): string => `Page ${page} of ${last} · ${total} challenges`,
  dayCount,
  progressText,
  ownTeamLine,
});

export { dayCount, ownTeamLine, progressText };
