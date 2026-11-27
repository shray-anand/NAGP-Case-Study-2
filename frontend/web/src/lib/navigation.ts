// The main navigation per role (contracts/web-routes.md). Navigation is a convenience only: every
// service enforces access itself (FR-033). Later slices add their links (Habits, Challenges,
// Analytics, Team view) to this table.
import type { Role } from './session.svelte';

export interface NavLink {
  href: string;
  label: string;
}

const HOME: NavLink = { href: '/', label: 'Home' };
const ADMINISTRATION: NavLink = { href: '/admin', label: 'Administration' };

const LINKS: Record<Role, readonly NavLink[]> = {
  employee: [HOME],
  manager: [HOME],
  admin: [HOME, ADMINISTRATION],
};

/** The links for `role`; none when signed out. */
export function linksFor(role: Role | null): readonly NavLink[] {
  return role ? LINKS[role] : [];
}
