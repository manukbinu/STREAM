/**
 * The permission codes of the Settings pages that are not for everybody, as the server writes them (CompanyERP/BuildingBlocks/Contracts/Authorization).
 * The screens use them to show or hide what the person may do; the server refuses what they may not, whatever the screen shows. The personal pages
 * (Typography, Theme, Navbar, Sidebar, Layout) are open to everyone who is signed in and need none.
 */
export const SETTINGS_PERMISSIONS = {
  loginPage: { view: 'settings.login-page.login-page.view', edit: 'settings.login-page.login-page.edit' },
  organizationDefaults: { view: 'settings.organization-defaults.organization-defaults.view', edit: 'settings.organization-defaults.organization-defaults.edit' },
} as const;
