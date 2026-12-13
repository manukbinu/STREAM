import { TestBed } from '@angular/core/testing';
import { Router, provideRouter, type ActivatedRouteSnapshot, type CanActivateFn, type Route, type RouterStateSnapshot } from '@angular/router';
import { PermissionStore } from '@erp/core';
import { LayoutPage } from './layout/layout';
import { LoginPageSettingsPage } from './login-page/login-page';
import { MailAccountPage } from './mail-account/mail-account-page';
import { NavbarPage } from './navbar/navbar';
import { OrganizationDefaultsPage } from './organization-defaults/organization-defaults';
import { SETTINGS_ROUTES } from './settings.routes';
import { SETTINGS_PERMISSIONS } from './settings-permissions';
import { SidebarPage } from './sidebar/sidebar';
import { ThemePage } from './theme/theme';
import { TypographyPage } from './typography/typography';
import { unsavedAppearanceGuard } from './unsaved-appearance.guard';
import { unsavedChangesGuard } from './unsaved-changes.guard';

describe('the Settings routes', () => {
  const routeOf = (path: string): Route => SETTINGS_ROUTES.find((candidate) => candidate.path === path) as Route;
  const loaded = (path: string) => (routeOf(path).loadComponent as () => Promise<unknown>)();

  it('are the eight menus of the module, each a screen of its own, and nothing else', () => {
    expect(SETTINGS_ROUTES.map((route) => route.path)).toEqual(['typography', 'theme', 'navbar', 'sidebar', 'layout', 'mail', 'login-page', 'organization-defaults']);
  });

  it('are loaded when they are opened, each with a title', async () => {
    const screens = {
      typography: TypographyPage,
      theme: ThemePage,
      navbar: NavbarPage,
      sidebar: SidebarPage,
      layout: LayoutPage,
      mail: MailAccountPage,
      'login-page': LoginPageSettingsPage,
      'organization-defaults': OrganizationDefaultsPage,
    };

    for (const [path, screen] of Object.entries(screens)) {
      expect(typeof routeOf(path).loadComponent).toBe('function');
      expect(await loaded(path), path).toBe(screen);
      expect(routeOf(path).title, path).toEqual(expect.any(String));
    }
  });

  describe.each(['typography', 'theme', 'navbar', 'sidebar', 'layout'])('the personal screen %s', (path) => {
    it('is open to everybody who is signed in, and asks before a preview that was not kept is thrown away', () => {
      expect(routeOf(path).canActivate).toBeUndefined();
      expect(routeOf(path).canDeactivate).toEqual([unsavedAppearanceGuard]);
    });
  });

  describe('the personal screen mail', () => {
    it('is open to everybody who is signed in, with no permission asked for, and asks before changes that were not saved are lost', () => {
      expect(routeOf('mail').canActivate).toBeUndefined();
      expect(routeOf('mail').canDeactivate).toEqual([unsavedChangesGuard]);
      expect(routeOf('mail').title).toBe('Mail');
    });
  });

  describe.each([
    ['login-page', SETTINGS_PERMISSIONS.loginPage.view, 'settings.login-page.login-page.view'],
    ['organization-defaults', SETTINGS_PERMISSIONS.organizationDefaults.view, 'settings.organization-defaults.organization-defaults.view'],
  ])('the administrators\' screen %s', (path, view, code) => {
    it('asks first before changes that were not saved are lost', () => {
      expect(routeOf(path).canDeactivate).toEqual([unsavedChangesGuard]);
    });

    it(`asks for ${code}, and for nothing else, as the server writes it`, async () => {
      expect(view).toBe(code);
      const asked: string[][] = [];
      TestBed.configureTestingModule({
        providers: [
          provideRouter([]),
          {
            provide: PermissionStore,
            useValue: {
              ensureLoaded: () => Promise.resolve(),
              canAny: (codes: readonly string[]) => {
                asked.push([...codes]);
                return codes.includes(view);
              },
            },
          },
        ],
      });
      const guards = routeOf(path).canActivate as CanActivateFn[];

      expect(guards).toHaveLength(1);
      const answer = await TestBed.runInInjectionContext(() => guards[0]({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));

      expect(asked).toEqual([[view]]);
      expect(answer).toBe(true);
    });

    it('sends a person who may not see it to the page that says so', async () => {
      TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: PermissionStore, useValue: { ensureLoaded: () => Promise.resolve(), canAny: () => false } }] });
      const guards = routeOf(path).canActivate as CanActivateFn[];

      const answer = await TestBed.runInInjectionContext(() => guards[0]({} as ActivatedRouteSnapshot, {} as RouterStateSnapshot));

      expect(TestBed.inject(Router).serializeUrl(answer as ReturnType<Router['parseUrl']>)).toBe('/forbidden');
    });
  });
});
