// Reading a TeamPulse token's claims and checking a stored session (research R11).
import { ROLES } from './constants.ts';
import type { Claims, Role, StoredSession } from './types.ts';

/** Decodes a JWT payload, or returns null when the token isn't a well-formed TeamPulse token. */
export function decodeClaims(token: string): Claims | null {
  const payload = token.split('.')[1];
  if (!payload) {
    return null;
  }
  try {
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
    const bytes = Uint8Array.from(atob(base64), (c) => c.charCodeAt(0));
    const claims = JSON.parse(new TextDecoder().decode(bytes)) as Partial<Claims>;
    if (
      typeof claims.sub !== 'string' ||
      typeof claims.team_id !== 'string' ||
      !ROLES.includes(claims.role as Role) ||
      (claims.managed_team_id !== undefined && typeof claims.managed_team_id !== 'string')
    ) {
      return null;
    }
    return claims as Claims;
  } catch {
    return null;
  }
}

/** Whether a value read from storage is a complete session. */
export function isStoredSession(value: unknown): value is StoredSession {
  if (typeof value !== 'object' || value === null) {
    return false;
  }
  const v = value as Record<string, unknown>;
  const optional = (x: unknown): boolean => x === null || typeof x === 'string';
  return (
    typeof v.accessToken === 'string' &&
    typeof v.expiresAt === 'string' &&
    !Number.isNaN(Date.parse(v.expiresAt)) &&
    typeof v.userId === 'string' &&
    ROLES.includes(v.role as Role) &&
    typeof v.teamId === 'string' &&
    optional(v.managedTeamId) &&
    optional(v.displayName) &&
    optional(v.teamName)
  );
}

/** sessionStorage, or null where it can't be used (private mode, blocked site data, no browser). */
export function browserStorage(): Storage | null {
  try {
    return typeof sessionStorage === 'undefined' ? null : sessionStorage;
  } catch {
    return null;
  }
}
