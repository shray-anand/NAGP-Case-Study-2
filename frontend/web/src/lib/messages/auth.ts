// The account and sign-in text (FR-007, FR-022): the dashboard's account section, and the sign-in
// and registration pages.

/** Text for the member's account. */
export const accountMessages = Object.freeze({
  heading: 'Your account',
  displayName: 'Display name',
  email: 'Email address',
  role: 'Role',
  team: 'Team',
  manages: 'Manages',
  /** The privacy promise (system design: managers see team trends only). */
  privacy: 'Your personal data stays yours: managers only ever see team-level trends.',
});

/** Text for the sign-in and registration pages. */
export const authMessages = Object.freeze({
  signInTitle: 'Sign in',
  signInIntro: 'Use the email address and password of your TeamPulse account.',
  signIn: 'Sign in',
  signingIn: 'Signing in…',
  /** The one message for every failed sign-in (FR-012). The problem body is never shown. */
  signInFailed: 'The email address or password is incorrect, or sign-in is temporarily blocked. Try again later.',
  newHere: 'New to TeamPulse?',
  registerLink: 'Register',
  registerTitle: 'Register',
  registerIntro: 'Join your team on TeamPulse. You start as an employee; an administrator can change your role later.',
  register: 'Register',
  registering: 'Registering…',
  alreadyRegistered: 'Already registered?',
  signInLink: 'Sign in',
  labels: Object.freeze({ email: 'Email address', displayName: 'Display name', password: 'Password', teamId: 'Team' }),
  displayNameHint: 'How your name appears to others. 1 to 100 characters.',
  passwordHint: '12 to 128 characters. A few unrelated words make a strong password.',
  teamHint: "Your team. Ask an administrator if it isn't listed.",
  loadingTeams: 'Loading teams…',
  chooseTeam: 'Choose a team',
});
