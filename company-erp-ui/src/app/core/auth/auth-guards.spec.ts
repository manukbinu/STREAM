import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRouteSnapshot, Router, RouterStateSnapshot, UrlTree, provideRouter } from '@angular/router';
import { PermissionStore } from '../authz/permission-store';
import { authenticatedGuard, guestGuard, passwordChangeGuard, permissionGuard } from './auth-guards';
import { AuthService } from './auth-service';

describe('route guards', () => {
  const authenticated = signal(false);
  const mustChange = signal(false);

  const route = (query: Record<string, string> = {}) => ({ queryParams: query }) as unknown as ActivatedRouteSnapshot;
  const state = (url: string) => ({ url }) as RouterStateSnapshot;

  function run(guard: (route: ActivatedRouteSnapshot, state: RouterStateSnapshot) => unknown, url = '/administration/companies', query: Record<string, string> = {}) {
    return TestBed.runInInjectionContext(() => guard(route(query), state(url)));
  }

  const target = (result: unknown) => TestBed.inject(Router).serializeUrl(result as UrlTree);

  beforeEach(() => {
    authenticated.set(false);
    mustChange.set(false);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: AuthService, useValue: { isAuthenticated: () => authenticated(), mustChangePassword: () => mustChange() } }],
    });
  });

  describe('authenticatedGuard', () => {
    it('lets a signed-in person in', () => {
      authenticated.set(true);

      expect(run(authenticatedGuard)).toBe(true);
    });

    it('sends someone who is not signed in to the sign-in page, remembering where they were going', () => {
      expect(target(run(authenticatedGuard, '/administration/companies?view=3'))).toBe('/login?returnUrl=%2Fadministration%2Fcompanies%3Fview%3D3');
    });

    it('does not remember the home page', () => {
      expect(target(run(authenticatedGuard, '/'))).toBe('/login');
    });

    it('sends someone who must change the password to do it first', () => {
      authenticated.set(true);
      mustChange.set(true);

      expect(target(run(authenticatedGuard, '/administration/users'))).toBe('/change-password?returnUrl=%2Fadministration%2Fusers');
    });
  });

  describe('guestGuard', () => {
    it('lets a signed-out person see the sign-in page', () => {
      expect(run(guestGuard, '/login')).toBe(true);
    });

    it('sends a signed-in person to the page they were going to, or home', () => {
      authenticated.set(true);

      expect(target(run(guestGuard, '/login', { returnUrl: '/administration/users' }))).toBe('/administration/users');
      expect(target(run(guestGuard, '/login'))).toBe('/');
    });

    it('does not follow a return address that leaves the site', () => {
      authenticated.set(true);

      expect(target(run(guestGuard, '/login', { returnUrl: '//evil.example' }))).toBe('/');
    });

    it('sends a person who must change the password there', () => {
      authenticated.set(true);
      mustChange.set(true);

      expect(target(run(guestGuard, '/login'))).toBe('/change-password');
    });
  });

  describe('passwordChangeGuard', () => {
    it('lets in anyone who is signed in: the person who has to change the password, and the one who chose to', () => {
      authenticated.set(true);
      expect(run(passwordChangeGuard, '/change-password')).toBe(true);

      mustChange.set(true);
      expect(run(passwordChangeGuard, '/change-password')).toBe(true);
    });

    it('sends someone who is not signed in to sign in first', () => {
      expect(target(run(passwordChangeGuard, '/change-password'))).toBe('/login');
      expect(target(run(passwordChangeGuard, '/change-password', { returnUrl: '/settings/theme' }))).toBe('/login?returnUrl=%2Fsettings%2Ftheme');
    });
  });

  describe('permissionGuard', () => {
    const allowed = new Set<string>();
    const ensureLoaded = vi.fn(() => Promise.resolve());

    beforeEach(() => {
      allowed.clear();
      ensureLoaded.mockClear();
      TestBed.overrideProvider(PermissionStore, {
        useValue: { ensureLoaded, canAny: (codes: readonly string[]) => codes.some((code) => allowed.has(code)) },
      });
    });

    it('waits for the permissions, then lets in someone who has any of them', async () => {
      allowed.add('b');

      expect(await run(permissionGuard('a', 'b'))).toBe(true);
      expect(ensureLoaded).toHaveBeenCalledOnce();
    });

    it('sends everyone else to the page that says they are not allowed', async () => {
      expect(target(await run(permissionGuard('a')))).toBe('/forbidden');
    });
  });
});
