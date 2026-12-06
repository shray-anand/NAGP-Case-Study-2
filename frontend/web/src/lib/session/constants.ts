// The session's storage key and the roles a token may carry (data-model.md section 9).
import type { Role } from './types.ts';

/** The sessionStorage key: the session survives a reload but not the closing of the tab. */
export const STORAGE_KEY = 'teampulse.session';

/** Every role, as contracts/openapi/identity.yaml lists them. */
export const ROLES: readonly Role[] = ['employee', 'manager', 'admin'];

/** Thrown when sign-in returns a token the app can't read. */
export const UNREADABLE_TOKEN = 'The session token could not be read.';
