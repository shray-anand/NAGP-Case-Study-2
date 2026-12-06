// The session's types (data-model.md section 9 AppSession).
import type { Role } from '#lib/api/types.ts';

export type { Role };

/** What sessionStorage holds for a signed-in member. */
export interface StoredSession {
  accessToken: string;
  expiresAt: string;
  userId: string;
  role: Role;
  teamId: string;
  managedTeamId: string | null;
  displayName: string | null;
  teamName: string | null;
}

/** The claims the app reads from the token payload. The signature isn't checked here: services do that. */
export interface Claims {
  sub: string;
  role: Role;
  team_id: string;
  managed_team_id?: string;
}
