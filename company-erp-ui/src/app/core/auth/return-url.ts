/** The pages a person must never be sent back to after signing in: they are where they came from. */
const AUTH_PAGES = ['/login', '/change-password'];

/**
 * A `returnUrl` that is safe to navigate to: a path inside this application. It is read from the address bar, so it is untrusted input:
 * anything that could leave the site (`//evil.example`, `/\evil.example`, `https://...`, `javascript:`), anything with a control
 * character, and the sign-in pages themselves are refused (null), so the person lands on the home page instead.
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

/** The query parameters that carry `url` to a sign-in page: nothing for the home page, which is where everyone lands anyway. */
export function returnQuery(url: string): Record<string, string> {
  const safe = safeReturnUrl(url);
  return safe !== null && safe !== '/' ? { returnUrl: safe } : {};
}
