// User-facing text shared across the app (FR-007, FR-022): errors, day names and the navigation.
// Sentence case, active voice; a value that needs data is a function.

/** Text used on every page. */
export const commonMessages = Object.freeze({
  appName: 'TeamPulse',
  /** A page's browser title, for example "Habits · TeamPulse". */
  pageTitle: (page: string): string => `${page} · TeamPulse`,
  /** Shown for network failures and server errors (FR-031). */
  genericError: 'Something went wrong. Try again.',
  /** The generic error with the correlation ID support needs. */
  withReference: (message: string, correlationId: string): string => `${message} (Reference: ${correlationId})`,
  today: 'Today',
  yesterday: 'Yesterday',
  retry: 'Retry',
  previous: 'Previous',
  next: 'Next',
  loading: 'Loading…',
  navHome: 'Home',
  navHabits: 'Habits',
  navChallenges: 'Challenges',
  navAnalytics: 'Analytics',
  navTeamView: 'Team view',
  navAdministration: 'Administration',
  mainNav: 'Main',
  menu: 'Menu',
  signOut: 'Sign out',
  signedIn: 'Signed in',
  /** The account line under the name: "manager · Platform Engineering". */
  accountMeta: (role: string, team: string | null): string => (team ? `${role} · ${team}` : role),
  notFoundTitle: 'Page not found',
  notFoundText: 'There is no page at this address. It may have moved, or the link may be wrong.',
  errorTitle: 'Something went wrong',
  errorText: "The page couldn't be loaded. Try again in a moment.",
  goHome: 'Go to the home page',
});
