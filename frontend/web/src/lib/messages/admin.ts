// The administration pages' text (FR-007; specs/002 US3, specs/005 US1). Sentence case, active
// voice; a value that needs data is a function.
import type { AccountStatus, Role } from '#lib/api/types.ts';

/** The text of /admin and its three pages. */
export const adminMessages = Object.freeze({
  title: 'Administration',
  intro: 'Manage teams, challenges and accounts.',
  areas: 'Administration areas',
  teams: 'Teams',
  teamsText: 'Create teams and see how many active members each has.',
  challenges: 'Challenges',
  challengesText: 'Create time-boxed team challenges, and delete those nobody has joined yet.',
  users: 'Users',
  usersText: 'Find accounts, change roles and managed teams, and deactivate or reactivate accounts.',
  changesNote:
    "Role and status changes apply at the user's next sign-in, within 60 minutes. Sessions issued before a change keep working until they expire.",
  usersTitle: 'Users',
  /** The page title: "Users · Administration". */
  areaTitle: (page: string): string => `${page} · Administration`,
  filterUsers: 'Filter users',
  team: 'Team',
  allTeams: 'All teams',
  selectedTeam: 'Selected team',
  role: 'Role',
  allRoles: 'All roles',
  status: 'Status',
  anyStatus: 'Any status',
  roleLabels: Object.freeze<Record<Role, string>>({ employee: 'Employee', manager: 'Manager', admin: 'Administrator' }),
  statusLabels: Object.freeze<Record<AccountStatus, string>>({ active: 'Active', deactivated: 'Deactivated' }),
  loadingUsers: 'Loading accounts…',
  noUsers: 'No accounts match these filters.',
  name: 'Name',
  email: 'Email',
  /** "Role for Eve". */
  roleFor: (name: string): string => `Role for ${name}`,
  /** "Team Eve manages". */
  managedTeamFor: (name: string): string => `Team ${name} manages`,
  chooseManagedTeam: 'Choose the managed team',
  saveRole: 'Save role',
  /** "Manages Finance". */
  manages: (team: string): string => `Manages ${team}`,
  deactivate: 'Deactivate',
  reactivate: 'Reactivate',
  userPages: 'User pages',
  /** "Page 2 of 3 · 45 accounts". */
  pageOf: (page: number, last: number, total: number): string => `Page ${page} of ${last} · ${total} accounts`,
  roleSaved: 'Saved. Applies at their next sign-in.',
  reactivated: 'Reactivated.',
  deactivated: 'Deactivated.',
  /** "Change Eve's role?" */
  roleQuestion: (name: string): string => `Change ${name}'s role?`,
  /** "Eve's role becomes Manager. This applies at their next sign-in, within 60 minutes." */
  roleDetail: (name: string, role: string): string =>
    `${name}'s role becomes ${role}. This applies at their next sign-in, within 60 minutes.`,
  changeRole: 'Change role',
  /** "Deactivate Eve?" */
  deactivateQuestion: (name: string): string => `Deactivate ${name}?`,
  deactivateDetail:
    "They can't sign in until an administrator reactivates them. Sessions already issued keep working until they expire.",
  deactivateConfirm: 'Deactivate account',
  /** "Reactivate Eve?" */
  reactivateQuestion: (name: string): string => `Reactivate ${name}?`,
  reactivateDetail: 'They can sign in again with their password.',
  reactivateConfirm: 'Reactivate account',
  teamsTitle: 'Teams',
  createTeam: 'Create a team',
  teamName: 'Team name',
  teamNameHint: '1 to 60 characters. Names are unique, ignoring case.',
  creating: 'Creating…',
  createTeamButton: 'Create team',
  /** "Created “Finance”." */
  createdName: (name: string): string => `Created “${name}”.`,
  allTeamsHeading: 'All teams',
  loadingTeams: 'Loading teams…',
  noTeams: 'No teams yet.',
  activeMembers: 'Active members',
  created: 'Created',
  teamPages: 'Team pages',
  /** "Page 2 of 3 · 45 teams". */
  teamPageOf: (page: number, last: number, total: number): string => `Page ${page} of ${last} · ${total} teams`,
  challengesTitle: 'Challenges',
  createChallenge: 'Create a challenge',
  challengeLabels: Object.freeze({
    name: 'Name',
    description: 'Description',
    activityType: 'Activity type',
    startDate: 'Start date',
    endDate: 'End date',
    target: 'Target days',
  }),
  nameHint: 'Up to 80 characters.',
  descriptionHint: 'Optional. Up to 500 characters.',
  activityTypeHint: 'Days of habits of this type count.',
  chooseActivityType: 'Choose an activity type',
  startDateHint: 'Today or later.',
  endDateHint: 'At most 90 days, counting both ends.',
  targetHint: "Done days each participant aims for, up to the challenge's number of days.",
  createChallengeButton: 'Create challenge',
  allChallenges: 'All challenges',
  loadingChallenges: 'Loading challenges…',
  noChallenges: 'No challenges yet.',
  dates: 'Dates',
  target: 'Target',
  actions: 'Actions',
  /** "2026-12-01 to 2026-12-30". */
  dateRange: (start: string, end: string): string => `${start} to ${end}`,
  delete: 'Delete',
  deleting: 'Deleting…',
  /** "Delete January Move", the delete button's name. */
  deleteNamed: (name: string): string => `Delete ${name}`,
  /** "Delete “January Move”?" */
  deleteQuestion: (name: string): string => `Delete “${name}”?`,
  deleteDetail: "This can't be undone. Only a challenge nobody has joined can be deleted.",
  deleteConfirm: 'Delete challenge',
  hasParticipants: "People have joined this challenge, so it can't be deleted.",
  challengePages: 'Challenge pages',
  /** "Page 2 of 3 · 45 challenges". */
  challengePageOf: (page: number, last: number, total: number): string =>
    `Page ${page} of ${last} · ${total} challenges`,
});
