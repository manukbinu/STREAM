import { inject } from '@angular/core';
import { Router, type CanActivateFn } from '@angular/router';
import { PermissionStore } from '../authz/permission-store';
import { AuthService } from './auth-service';
import { returnQuery, safeReturnUrl } from './return-url';

/**
 * For every page of the application: signed in, and not obliged to change the password first. Anyone else is sent to the sign-in page
 * with the page they asked for, so they come back to it. (A session that ends while someone is already on a page is handled by
 * `SessionRouter`; a guard only runs when navigating.)
 */
export const authenticatedGuard: CanActivateFn = (_route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return router.createUrlTree(['/login'], { queryParams: returnQuery(state.url) });
  }
  if (auth.mustChangePassword()) {
    return router.createUrlTree(['/change-password'], { queryParams: returnQuery(state.url) });
  }
  return true;
};

/** For the sign-in page: someone who is already signed in has no business there. */
export const guestGuard: CanActivateFn = (route) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  if (!auth.isAuthenticated()) {
    return true;
  }
  if (auth.mustChangePassword()) {
    return router.createUrlTree(['/change-password']);
  }
  return router.parseUrl(safeReturnUrl(route.queryParams['returnUrl']) ?? '/');
};

/**
 * For the change-password page: anyone who is signed in, whether an administrator made them come (then nothing else is open to them) or
 * they chose to from the user menu. Someone who is not signed in goes to sign in first.
 */
export const passwordChangeGuard: CanActivateFn = (route, state) => {
  const auth = inject(AuthService);
  const router = inject(Router);

  return auth.isAuthenticated()
    ? true
    : router.createUrlTree(['/login'], { queryParams: returnQuery(safeReturnUrl(route.queryParams['returnUrl']) ?? state.url) });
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
