import { Routes } from '@angular/router';
import { NavigationService, authenticatedGuard, guestGuard, passwordChangeGuard } from '@erp/core';
import { inject } from '@angular/core';
import { DEV_ROUTES } from './features/dev/dev.routes';

/** The title of a page the menu lists but nothing answers yet: the menu entry's own name. */
const titleFromMenu = (_route: unknown, state: { url: string }) => inject(NavigationService).trail(state.url).at(-1)?.name ?? 'Page not found';

export const routes: Routes = [
  // --- before and around signing in: no menu, no shell ---
  {
    path: 'login',
    canActivate: [guestGuard],
    title: 'Sign in',
    data: { productTitle: true },
    loadComponent: () => import('./features/auth/login/login').then((module) => module.LoginPage),
  },
  {
    path: 'change-password',
    canActivate: [passwordChangeGuard],
    title: 'Change password',
    data: { productTitle: true },
    loadComponent: () => import('./features/auth/change-password/change-password').then((module) => module.ChangePasswordPage),
  },

  // Developer pages such as the UI kit. Empty in production builds: angular.json swaps in dev.routes.production.ts.
  ...DEV_ROUTES,

  // --- everything else needs a signed-in person, and is shown inside the shell ---
  {
    path: '',
    canActivate: [authenticatedGuard],
    loadComponent: () => import('./layout/shell/shell').then((module) => module.Shell),
    children: [
      { path: '', pathMatch: 'full', title: 'Home', loadComponent: () => import('./features/home/home').then((module) => module.HomePage) },
      { path: 'settings', loadChildren: () => import('./features/settings/settings.routes').then((module) => module.SETTINGS_ROUTES) },
      { path: 'administration', loadChildren: () => import('./features/administration/administration.routes').then((module) => module.ADMINISTRATION_ROUTES) },
      { path: 'forbidden', title: 'Not allowed', loadComponent: () => import('./features/system/forbidden/forbidden').then((module) => module.ForbiddenPage) },
      // The menu lists screens that arrive in later stages; they land here as placeholders, and a route that is not in the menu is "not found".
      { path: '**', title: titleFromMenu, loadComponent: () => import('./features/system/unbuilt/unbuilt').then((module) => module.UnbuiltPage) },
    ],
  },
];
