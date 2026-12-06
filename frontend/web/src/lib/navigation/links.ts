// The links the main navigation shows for a role (contracts/web-routes.md).
import type { Role } from '#lib/session/types.ts';
import { LINKS } from './constants.ts';
import type { NavLink } from './types.ts';

/** The links for `role`; none when signed out. */
export function linksFor(role: Role | null): readonly NavLink[] {
  return role ? LINKS[role] : [];
}
