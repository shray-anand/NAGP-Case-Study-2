// The signed-in session (data-model.md section 9 AppSession, research R11). A runes class, not a
// store: one instance, read anywhere, kept in sessionStorage so it survives a reload but not the
// closing of the tab.
import type { Account, SessionResponse } from '#lib/api/types.ts';
import { browserStorage, decodeClaims, isStoredSession } from './claims.ts';
import { STORAGE_KEY, UNREADABLE_TOKEN } from './constants.ts';
import type { Role, StoredSession } from './types.ts';

/** The member's session: token, identity and names, mirrored to sessionStorage. */
export class Session {
  accessToken = $state<string | null>(null);
  expiresAt = $state<string | null>(null);
  userId = $state<string | null>(null);
  role = $state<Role | null>(null);
  teamId = $state<string | null>(null);
  managedTeamId = $state<string | null>(null);
  displayName = $state<string | null>(null);
  teamName = $state<string | null>(null);

  readonly #storage: Storage | null;
  readonly #now: () => number;

  constructor(storage: Storage | null = browserStorage(), now: () => number = Date.now) {
    this.#storage = storage;
    this.#now = now;
    this.#restore();
  }

  /** True while there is a token that hasn't reached its expiry. */
  get isValid(): boolean {
    return this.accessToken !== null && this.expiresAt !== null && Date.parse(this.expiresAt) > this.#now();
  }

  /** Stores a session from sign-in or registration. The names arrive later, from GET /me. */
  signIn(session: SessionResponse): void {
    const claims = decodeClaims(session.accessToken);
    if (!claims) {
      throw new Error(UNREADABLE_TOKEN);
    }
    this.#apply({
      accessToken: session.accessToken,
      expiresAt: session.expiresAt,
      userId: claims.sub,
      role: claims.role,
      teamId: claims.team_id,
      managedTeamId: claims.role === 'manager' ? (claims.managed_team_id ?? null) : null,
      displayName: null,
      teamName: null,
    });
  }

  /** Adds the display name and team name from GET /me. */
  setProfile(account: Account): void {
    this.displayName = account.displayName;
    this.teamName = account.team.name;
    this.#save();
  }

  /** Forgets the session: on sign-out, on expiry and on a 401 to a request that carried the token. */
  signOut(): void {
    this.accessToken = null;
    this.expiresAt = null;
    this.userId = null;
    this.role = null;
    this.teamId = null;
    this.managedTeamId = null;
    this.displayName = null;
    this.teamName = null;
    try {
      this.#storage?.removeItem(STORAGE_KEY);
    } catch {
      // Storage can be unavailable (private mode, blocked site data). Memory is cleared anyway.
    }
  }

  /** Puts a stored session in place and saves it. */
  #apply(stored: StoredSession): void {
    this.accessToken = stored.accessToken;
    this.expiresAt = stored.expiresAt;
    this.userId = stored.userId;
    this.role = stored.role;
    this.teamId = stored.teamId;
    this.managedTeamId = stored.managedTeamId;
    this.displayName = stored.displayName;
    this.teamName = stored.teamName;
    this.#save();
  }

  /** Writes the session to storage, once it is complete. */
  #save(): void {
    if (
      this.accessToken === null ||
      this.expiresAt === null ||
      this.userId === null ||
      this.role === null ||
      this.teamId === null
    ) {
      return;
    }
    const stored: StoredSession = {
      accessToken: this.accessToken,
      expiresAt: this.expiresAt,
      userId: this.userId,
      role: this.role,
      teamId: this.teamId,
      managedTeamId: this.managedTeamId,
      displayName: this.displayName,
      teamName: this.teamName,
    };
    try {
      this.#storage?.setItem(STORAGE_KEY, JSON.stringify(stored));
    } catch {
      // Without storage the session lasts until the page reloads.
    }
  }

  // Read once at start-up. A corrupt or expired entry is discarded.
  #restore(): void {
    let raw: string | null;
    try {
      raw = this.#storage?.getItem(STORAGE_KEY) ?? null;
    } catch {
      return;
    }
    if (raw === null) {
      return;
    }
    let parsed: unknown;
    try {
      parsed = JSON.parse(raw);
    } catch {
      parsed = null;
    }
    if (!isStoredSession(parsed) || Date.parse(parsed.expiresAt) <= this.#now()) {
      this.signOut();
      return;
    }
    this.#apply(parsed);
  }
}

/** The app's one session. */
export const session = new Session();
