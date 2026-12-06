// The ?returnTo= check (contracts/web-routes.md, research R11). Only a same-origin path is
// followed, so a crafted sign-in link can't send someone to another site after they sign in.
import { DELETE_CODE, LAST_CONTROL_CODE } from './constants.ts';

/** Whether `value` holds a control character, which browsers strip, so "/\t/evil" could become "//evil". */
function hasControlCharacter(value: string): boolean {
  return [...value].some((c) => {
    const code = c.charCodeAt(0);
    return code <= LAST_CONTROL_CODE || code === DELETE_CODE;
  });
}

/** `value` when it is a safe path in this app, otherwise `/`. */
export function safeReturnTo(value: string | null | undefined): string {
  if (
    !value ||
    !value.startsWith('/') ||
    value.startsWith('//') ||
    value.includes('\\') ||
    hasControlCharacter(value)
  ) {
    return '/';
  }
  return value;
}

/** The sign-in page, asking to come back to `url` afterwards. */
export function signInUrl(url: URL): string {
  return `/signin?returnTo=${encodeURIComponent(url.pathname + url.search)}`;
}
