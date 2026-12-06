// The main navigation per role (contracts/web-routes.md). Navigation is a convenience only: every
// service enforces access itself (FR-033).
import { commonMessages } from '#lib/messages/common.ts';
import type { Role } from '#lib/session/types.ts';
import type { NavLink } from './types.ts';

const HOME: NavLink = { href: '/', label: commonMessages.navHome };
const HABITS: NavLink = { href: '/habits', label: commonMessages.navHabits };
const CHALLENGES: NavLink = { href: '/challenges', label: commonMessages.navChallenges };
const ANALYTICS: NavLink = { href: '/analytics', label: commonMessages.navAnalytics };
const TEAM_VIEW: NavLink = { href: '/manager', label: commonMessages.navTeamView };
const ADMINISTRATION: NavLink = { href: '/admin', label: commonMessages.navAdministration };

/**
 * Habits are everyone's own (specs/003 FR-028), every role takes part in challenges (specs/005) and
 * has their own analytics; managers and administrators also get the team view (specs/006).
 */
export const LINKS: Readonly<Record<Role, readonly NavLink[]>> = {
  employee: [HOME, HABITS, CHALLENGES, ANALYTICS],
  manager: [HOME, HABITS, CHALLENGES, ANALYTICS, TEAM_VIEW],
  admin: [HOME, HABITS, CHALLENGES, ANALYTICS, TEAM_VIEW, ADMINISTRATION],
};

/** The collapsible link list's id, named by the Menu button's aria-controls (R10). */
export const NAV_LIST_ID = 'main-nav-links';
