/** The public API, as the browser sees it: one origin, versioned, grouped by module (the gateway decides which service answers). */
export const API_PREFIX = '/api/v1';

/** Header names the API uses (CompanyERP/BuildingBlocks/Contracts/ErpHeaders.cs). */
export const ErpHeaders = {
  correlationId: 'X-Correlation-Id',
  companyId: 'X-Company-Id',
  branchId: 'X-Branch-Id',
  financialPeriodId: 'X-Financial-Period-Id',
  authzVersion: 'X-Authz-Version',
  client: 'X-Erp-Client',
} as const;

/** The value of the client header the web application sends on the calls that use the refresh cookie. */
export const WEB_CLIENT = 'web';

/** Whether `url` is a call to this application's API (the interceptors leave everything else alone). */
export function isApiUrl(url: string): boolean {
  return pathOf(url).startsWith(`${API_PREFIX}/`);
}

/**
 * The sign-in, refresh and sign-out calls, which use the refresh cookie, and the two forgotten-password calls, which the server protects the same way: they
 * say which client they are, and carry no bearer token and no working context.
 */
export function isCookieAuthUrl(url: string): boolean {
  const path = pathOf(url);
  return ['login', 'refresh', 'logout', 'forgot-password', 'reset-password'].some((action) => path === `${API_PREFIX}/auth/${action}`);
}

/** Calls that need no working context (company, branch, period): authentication, the signed-in user, public branding, the user's own preferences. */
export function isContextFreeUrl(url: string): boolean {
  const path = pathOf(url);
  return (
    path.startsWith(`${API_PREFIX}/auth/`) ||
    path === `${API_PREFIX}/me` ||
    path.startsWith(`${API_PREFIX}/me/`) ||
    path.startsWith(`${API_PREFIX}/public/`) ||
    path === `${API_PREFIX}/settings/preferences`
  );
}

/** Calls that are open to everyone: no bearer token is sent and a 401 on them is not about the session. */
export function isAnonymousUrl(url: string): boolean {
  return isCookieAuthUrl(url) || pathOf(url).startsWith(`${API_PREFIX}/public/`);
}

function pathOf(url: string): string {
  const query = url.search(/[?#]/);
  const withoutQuery = query === -1 ? url : url.slice(0, query);

  // An absolute URL (a test, a different origin) is reduced to its path.
  return /^[a-z][a-z0-9+.-]*:\/\//i.test(withoutQuery) ? new URL(withoutQuery).pathname : withoutQuery;
}
