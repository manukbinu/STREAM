import { inject } from '@angular/core';
import { Router, type CanActivateFn } from '@angular/router';
import { PermissionStore } from '../authz/permission-store';
import { AuthService } from './auth-service';
import { HOME_URL, returnQuery } from './return-url';

/**
 * For every page of the application: signed in, and not obliged to change the password first. Anyone who is not signed in is sent to the sign-in
 * page, and nothing is kept of the page they asked for: signing in always starts at the dashboard (docs/adr/0064). (A session that ends while
 * someone is already on a page is handled by `SessionRouter`; a guard only runs when navigating.)
 *
 * Someone who is signed in and has to change the password first comes back to the page they asked for once it is changed: that is an
 * interruption of what they were doing, not a sign-in.
 */
export const authenticatedGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/login']);
  }
  if (auth.mustChangePassword()) {
    return router.createUrlTree(['/change-password'], { queryParams: returnQuery(state.url) });
  }
  return true;
};

/** For the sign-in page: someone who is already signed in has no business there, and goes to the dashboard. */
export const guestGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return true;
  }
  return router.parseUrl(auth.mustChangePassword() ? '/change-password' : HOME_URL);
};

/**
 * For the change-password page: anyone who is signed in, whether an administrator made them come (then nothing else is open to them) or
 * they chose to from the user menu. Someone who is not signed in goes to sign in first, and from there to the dashboard like everyone else.
 */
export const passwordChangeGuard: CanActivateFn = () => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth.isAuthenticated() ? true : router.createUrlTree(['/login']);
};

/**
 * For a page that needs a permission to open (any of `codes`). It waits for the permissions, so it never decides on an empty set.
 * The page's own API calls are refused without the permission regardless; this only avoids showing a page that cannot work.
 */
export function permissionGuard(...codes: readonly string[]): CanActivateFn {
  return async () => {
    const permissions = inject(PermissionStore);
    const router = inject(Router);

    await permissions.ensureLoaded();
    return permissions.canAny(codes) ? true : router.parseUrl('/forbidden');
  };
}
