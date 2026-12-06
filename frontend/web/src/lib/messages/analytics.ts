// The analytics pages' text (FR-007, specs/006 contracts/web-routes.md "Withheld data" and "States on
// each page"). Sentence case, active voice; a value that needs data is a function.
import type { AnalyticsRange } from '#lib/analytics/types.ts';

/** The text of /analytics, /manager and their shared parts. */
export const analyticsMessages = Object.freeze({
  withheldNote:
    'Figures from fewer than 3 people are hidden to protect individuals. Totals include only the figures shown.',
  withheldSummary: 'Not enough contributors in this period',
  allWithheld: 'Not enough contributors in this period yet. Figures appear once at least 3 people have logged.',
  teamForbidden: "You can't view this team's analytics.",
  nothingLogged: 'Nothing logged in this period yet.',
  allActivityTypes: 'All activity types',
  filterAnalytics: 'Filter analytics',
  activityType: 'Activity type',
  allTypes: 'All types',
  period: 'Period',
  rangeLabels: Object.freeze<Record<AnalyticsRange, string>>({
    '7': 'Last 7 days',
    '30': 'Last 30 days',
    '90': 'Last 90 days',
    custom: 'Custom',
  }),
  from: 'From',
  to: 'To',
  /** "Up to 90 days, within the last year." */
  rangeHint: (days: number): string => `Up to ${days} days, within the last year.`,
  contributors: 'Contributors',
  done: 'Done',
  missed: 'Missed',
  completionRate: 'Completion rate',
  /** "67%". */
  percent: (value: number): string => `${value}%`,
  /** A rate the service couldn't compute (no entries). */
  noRate: '–',
  /** "last 30 days", or "2026-11-01 to 2026-11-20" for a custom range. */
  periodText: (range: AnalyticsRange, from: string, to: string): string =>
    range === 'custom' ? `${from} to ${to}` : `last ${range} days`,
  analyticsTitle: 'Analytics',
  analyticsIntro: "Your own progress, and your team's as a whole. Nobody else sees your figures.",
  you: 'You',
  yourSummary: 'Your summary',
  habitsCompleted: 'Habits completed',
  mineUnavailable: 'Your analytics are temporarily unavailable.',
  goToHabits: 'Go to your habits',
  /** "Completion rate, last 30 days". */
  completionCaption: (period: string): string => `Completion rate, ${period}`,
  /** "Done days by activity type, last 30 days". */
  doneCaption: (period: string): string => `Done days by activity type, ${period}`,
  /** "Streaks by activity type, last 30 days". */
  streaksCaption: (period: string): string => `Streaks by activity type, ${period}`,
  streaksByType: 'Streaks by activity type',
  /** "Longest run in this period: 3 days". */
  longestRun: (days: string): string => `Longest run in this period: ${days}`,
  /** "Best streak: 7 days". */
  bestStreak: (days: string): string => `Best streak: ${days}`,
  yourTeam: 'Your team',
  teamUnavailable: "Your team's analytics are temporarily unavailable.",
  /** "Team completion rate, last 30 days". */
  teamCompletionCaption: (period: string): string => `Team completion rate, ${period}`,
  teamViewTitle: 'Team view',
  /** "Team view: Platform". */
  teamViewHeading: (name: string | null): string => (name ? `Team view: ${name}` : 'Team view'),
  teamViewIntro:
    "Your team's figures as a whole. Individual members' figures are never shown, and any figure from fewer than 3 people is hidden.",
  team: 'Team',
  chooseTeam: 'Choose a team',
  chooseTeamText: 'Choose a team to see its analytics.',
  noManagedTeam: "You don't manage a team yet.",
  managedTeamUnavailable: "This team's analytics are temporarily unavailable.",
  /** "Summary, last 30 days". */
  summaryHeading: (period: string): string => `Summary, ${period}`,
  /** "Completion rate, all activity types, last 30 days". */
  typeCompletionCaption: (type: string, period: string): string => `Completion rate, ${type.toLowerCase()}, ${period}`,
  /** "Completion rate by activity type, last 30 days". */
  byTypeCaption: (period: string): string => `Completion rate by activity type, ${period}`,
});
