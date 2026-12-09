import { InjectionToken } from '@angular/core';

/**
 * What the library needs to know about the signed-in user: nothing more than "may they do this?". The application provides the
 * real checker (Stage 3 and 6, from the user's security snapshot); the library never touches HTTP or application state.
 *
 * `can` is called while a component computes its state, so an implementation must read signals: that is what makes menus and
 * buttons appear and disappear while the user keeps working, as their permissions change.
 *
 * This is convenience only. The backend is always the authority: it refuses what the UI hides.
 */
export interface PermissionChecker {
  can(permission: string): boolean;
}

/** Until the application provides one, everything is allowed, so the library works on its own (UI kit, tests, login page). */
export const PERMISSION_CHECKER = new InjectionToken<PermissionChecker>('PERMISSION_CHECKER', {
  factory: () => ({ can: () => true }),
});

/**
 * What a control does when the user lacks its permission. One policy for the whole application, set here once, with a
 * per-control override:
 *  - `hide`:    the control is not shown (the default; nothing to be tempted by or to explain);
 *  - `disable`: it is shown but inert, with the reason available to screen readers and on hover.
 */
export type DeniedBehavior = 'hide' | 'disable';

export const PERMISSION_DENIED_BEHAVIOR = new InjectionToken<DeniedBehavior>('PERMISSION_DENIED_BEHAVIOR', {
  factory: () => 'hide',
});
