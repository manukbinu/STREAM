/**
 * Where a person lands after signing in: the dashboard, always, whatever page they were on when the session ended and whatever page the address
 * asked for (docs/adr/0064). A link that was opened while signed out is opened again from there.
 */
export const HOME_URL = '/';

/** The pages a person must never be sent back to: they are where they came from. */
const AUTH_PAGES = ['/login', '/change-password'];

/**
 * A `returnUrl` that is safe to navigate to: a path inside this application. It is what the change-password page goes back to (a person who
 * chose to change their password, or was made to in the middle of their work, carries on where they were); signing in never reads one. It is
 * read from the address bar, so it is untrusted input: anything that could leave the site (`//evil.example`, `/\evil.example`, `https://...`,
 * `javascript:`), anything with a control character, and the sign-in pages themselves are refused (null), so the person lands on the home page
 * instead.
 */
export function safeReturnUrl(value: unknown): string | null {
  if (typeof value !== 'string' || value.length === 0 || value.length > 2000) {
    return null;
  }

  // eslint-disable-next-line no-control-regex
  if (!value.startsWith('/') || value.startsWith('//') || value.startsWith('/\\') || /[\u0000-\u001f\u007f\\]/.test(value)) {
    return null;
  }

  const path = value.split(/[?#]/, 1)[0];
  return AUTH_PAGES.includes(path) ? null : value;
}

/** The query parameters that carry `url` to the change-password page: nothing for the home page, which is where everyone lands anyway. */
export function returnQuery(url: string): Record<string, string> {
  const safe = safeReturnUrl(url);
  return safe !== null && safe !== '/' ? { returnUrl: safe } : {};
}
