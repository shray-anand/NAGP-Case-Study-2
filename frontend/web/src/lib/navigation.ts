// The main navigation per role (contracts/web-routes.md). Navigation is a convenience only: every
// service enforces access itself (FR-033). Later slices add their links (Habits, Challenges,
// Analytics, Team view) to this table.
import type { Role } from './session.svelte';

export interface NavLink {
  href: string;
  label: string;
}

const HOME: NavLink = { href: '/', label: 'Home' };
const HABITS: NavLink = { href: '/habits', label: 'Habits' };
const CHALLENGES: NavLink = { href: '/challenges', label: 'Challenges' };
const ADMINISTRATION: NavLink = { href: '/admin', label: 'Administration' };

// Habits are everyone's own (specs/003-habits-activity-logging FR-028), and every role can take part
// in challenges (specs/005-challenges-leaderboards-badges contracts/web-routes.md): the same links
// for every role.
const LINKS: Record<Role, readonly NavLink[]> = {
  employee: [HOME, HABITS, CHALLENGES],
  manager: [HOME, HABITS, CHALLENGES],
  admin: [HOME, HABITS, CHALLENGES, ADMINISTRATION],
};

/** The links for `role`; none when signed out. */
export function linksFor(role: Role | null): readonly NavLink[] {
  return role ? LINKS[role] : [];
}
