import { Routes } from '@angular/router';

export const routes: Routes = [
  {
    // Foundation page for Stage 1; the login page and application shell replace it in Stage 4.
    path: '',
    pathMatch: 'full',
    loadComponent: () => import('./features/system-status/system-status').then((module) => module.SystemStatusPage),
  },
  { path: '**', redirectTo: '' },
];
