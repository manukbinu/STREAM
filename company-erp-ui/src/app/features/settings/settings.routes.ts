import { Routes } from '@angular/router';
import { permissionGuard } from '@erp/core';
import { SETTINGS_PERMISSIONS } from './settings-permissions';
import { unsavedAppearanceGuard } from './unsaved-appearance.guard';
import { unsavedChangesGuard } from './unsaved-changes.guard';

/**
 * The Settings screens, loaded together and only when one of them is opened (the guards and the pages use the whole component library, which the sign-in
 * page does not need).
 *
 *  - The personal screens (Typography, Theme, Navbar, Sidebar, Layout) are open to everyone who is signed in. What a person changes on one is a preview on the
 *    whole application, so leaving with a preview that was not kept asks first.
 *  - Mail is personal too, and open to everyone who is signed in, but it is not an appearance: it holds a form, and leaving with changes that were not
 *    saved asks first, as the administrators' screens do.
 *  - The Login Page and the Organization Defaults are for the people who may see them, and ask first before leaving changes that were not saved.
 */
export const SETTINGS_ROUTES: Routes = [
  {
    path: 'typography',
    title: 'Typography',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./typography/typography').then((module) => module.TypographyPage),
  },
  {
    path: 'theme',
    title: 'Theme',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./theme/theme').then((module) => module.ThemePage),
  },
  {
    path: 'navbar',
    title: 'Navbar',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./navbar/navbar').then((module) => module.NavbarPage),
  },
  {
    path: 'sidebar',
    title: 'Sidebar',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./sidebar/sidebar').then((module) => module.SidebarPage),
  },
  {
    path: 'layout',
    title: 'Layout',
    canDeactivate: [unsavedAppearanceGuard],
    loadComponent: () => import('./layout/layout').then((module) => module.LayoutPage),
  },
  {
    path: 'mail',
    title: 'Mail',
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./mail-account/mail-account-page').then((module) => module.MailAccountPage),
  },
  {
    path: 'login-page',
    title: 'Login page',
    canActivate: [permissionGuard(SETTINGS_PERMISSIONS.loginPage.view)],
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./login-page/login-page').then((module) => module.LoginPageSettingsPage),
  },
  {
    path: 'organization-defaults',
    title: 'Organization defaults',
    canActivate: [permissionGuard(SETTINGS_PERMISSIONS.organizationDefaults.view)],
    canDeactivate: [unsavedChangesGuard],
    loadComponent: () => import('./organization-defaults/organization-defaults').then((module) => module.OrganizationDefaultsPage),
  },
];
