import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { AuthService } from '../auth/auth-service';
import { NavigationService, type NavigationNode } from './navigation-service';

const URL = '/api/v1/me/navigation';

const node = (code: string, name: string, kind: NavigationNode['kind'], route: string | null = null, items: NavigationNode[] = []): NavigationNode => ({
  code,
  name,
  kind,
  icon: null,
  route,
  items,
});

const MODULES: NavigationNode[] = [
  node('administration', 'Administration', 'module', null, [
    node('administration.basic', 'Basic', 'section', null, [
      node('administration.basic.companies', 'Companies', 'menu', '/administration/companies'),
      node('administration.basic.users', 'Users', 'menu', null, [
        node('administration.basic.users.user', 'User', 'page', '/administration/users'),
        node('administration.basic.users.access', 'User access', 'page', '/administration/users/access'),
      ]),
    ]),
  ]),
  node('settings', 'Settings', 'module', null, [node('settings.theme', 'Theme', 'menu', '/settings/theme')]),
];

describe('NavigationService', () => {
  const ready = signal(false);

  beforeEach(() => {
    ready.set(false);
    vi.useFakeTimers({ toFake: ['Date'] });
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: AuthService, useValue: { isReady: () => ready() } }],
    });
  });

  afterEach(() => {
    vi.useRealTimers();
    TestBed.inject(HttpTestingController).verify();
  });

  const http = () => TestBed.inject(HttpTestingController);

  async function loaded(version = 9) {
    const service = TestBed.inject(NavigationService);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    http().expectOne(URL).flush({ version, modules: MODULES });
    await vi.waitFor(() => expect(service.status()).toBe('ready'));
    return service;
  }

  it('is empty until the person is signed in', () => {
    const service = TestBed.inject(NavigationService);
    TestBed.tick();

    expect(service.status()).toBe('idle');
    expect(service.modules()).toEqual([]);
    http().expectNone(URL);
  });

  it('holds the menu the server built, in the order it sent it', async () => {
    const service = await loaded();

    expect(service.modules().map((module) => module.name)).toEqual(['Administration', 'Settings']);
    expect(service.version()).toBe(9);
  });

  it('forgets the menu at sign-out', async () => {
    const service = await loaded();

    ready.set(false);
    TestBed.tick();

    expect(service.modules()).toEqual([]);
    expect(service.status()).toBe('idle');
  });

  it('fetches the menu again when a response carries a newer version', async () => {
    const service = await loaded(9);
    vi.setSystemTime(Date.now() + 5_000);

    service.observe(9);
    http().expectNone(URL);
    service.observe(10);
    http().expectOne(URL).flush({ version: 10, modules: [MODULES[1]] });

    await vi.waitFor(() => expect(service.modules().map((module) => module.code)).toEqual(['settings']));
  });

  describe('trail', () => {
    it('leads from the module to the page whose route it is given', async () => {
      const service = await loaded();

      expect(service.trail('/administration/companies').map((entry) => entry.name)).toEqual(['Administration', 'Basic', 'Companies']);
      expect(service.trail('/administration/users/access').map((entry) => entry.name)).toEqual(['Administration', 'Basic', 'Users', 'User access']);
      expect(service.trail('/settings/theme').map((entry) => entry.name)).toEqual(['Settings', 'Theme']);
    });

    it('ignores the query string and the fragment, because records open as modals over their list', async () => {
      const service = await loaded();

      expect(service.trail('/administration/companies?view=3#x').map((entry) => entry.name)).toEqual(['Administration', 'Basic', 'Companies']);
    });

    it('is empty for a route that is not in the menu', async () => {
      const service = await loaded();

      expect(service.trail('/nowhere')).toEqual([]);
      expect(service.trail('/administration')).toEqual([]);
    });
  });
});
