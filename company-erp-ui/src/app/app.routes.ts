import { Routes } from '@angular/router';
import { DEV_ROUTES } from './features/dev/dev.routes';

export const routes: Routes = [
  {
    // Foundation page until the login page and application shell replace it in Stage 4.
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/system-status/system-status').then((module) => module.SystemStatusPage),
  },
  // Developer pages such as the UI kit. Empty in production builds: angular.json swaps in dev.routes.production.ts.
  ...DEV_ROUTES,
  { path: '**', redirectTo: '' },
];
