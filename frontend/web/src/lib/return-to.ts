// The ?returnTo= check (contracts/web-routes.md, research R11). Only a same-origin path is
// followed, so a crafted sign-in link can't send someone to another site after they sign in.

/** `value` when it is a safe path in this app, otherwise `/`. */
export function safeReturnTo(value: string | null | undefined): string {
  if (
    !value ||
    !value.startsWith('/') ||
    value.startsWith('//') ||
    value.includes('\\') ||
    // Control characters, which browsers strip, could turn "/\t/evil" into "//evil".
    /[\u0000-\u001f\u007f]/.test(value)
  ) {
    return '/';
  }
  return value;
}

/** The sign-in page, asking to come back to `url` afterwards. */
export function signInUrl(url: URL): string {
  return `/signin?returnTo=${encodeURIComponent(url.pathname + url.search)}`;
}
