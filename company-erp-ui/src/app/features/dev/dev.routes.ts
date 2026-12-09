import { Routes } from '@angular/router';

/**
 * Pages for people building the application, never for its users. Production builds do not contain this file: angular.json
 * replaces it with dev.routes.production.ts, so the pages and everything only they use are not in what is shipped.
 */
export const DEV_ROUTES: Routes = [
  {
    path: 'dev/ui-kit',
    title: 'UI kit',
    loadComponent: () => import('./ui-kit/ui-kit').then((module) => module.UiKitPage),
  },
  {
    // The foundation page of Stage 1: whether the gateway and each service are up. A diagnostic for people running the platform.
    path: 'dev/system-status',
    title: 'System status',
    loadComponent: () => import('./system-status/system-status').then((module) => module.SystemStatusPage),
  },
];
