import { Routes } from '@angular/router';
import { unsavedAppearanceGuard } from './unsaved-appearance.guard';

/**
 * The Settings screens that exist so far, loaded together and only when one of them is opened (the guard and the pages use the whole
 * component library, which the sign-in page does not need). A Settings entry that has no screen yet is not here: it lands on the
 * placeholder like every other entry of the menu.
 */
export const SETTINGS_ROUTES: Routes = [
  {
    path: 'theme',
    title: 'Theme',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./theme/theme').then((module) => module.ThemePage),
  },
  {
    path: 'typography',
    title: 'Typography',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./typography/typography').then((module) => module.TypographyPage),
  },
];
