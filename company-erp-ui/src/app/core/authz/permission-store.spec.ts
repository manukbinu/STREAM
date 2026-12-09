import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach, vi } from 'vitest';
import { AuthService } from '../auth/auth-service';
import { PermissionStore } from './permission-store';

const URL = '/api/v1/me/permissions';

describe('PermissionStore', () => {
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

  async function loaded(version = 5, permissions = ['administration.basic.companies.company.view']) {
    const store = TestBed.inject(PermissionStore);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    http().expectOne(URL).flush({ version, permissions });
    await vi.waitFor(() => expect(store.status()).toBe('ready'));
    return store;
  }

  it('knows nothing, and allows nothing, until the person is signed in and the permissions have arrived', () => {
    const store = TestBed.inject(PermissionStore);
    TestBed.tick();

    expect(store.status()).toBe('idle');
    expect(store.can('administration.basic.companies.company.view')).toBe(false);
    http().expectNone(URL);
  });

  it('fetches the permissions as soon as the person may use the application', async () => {
    const store = await loaded(5, ['a.view', 'b.edit']);

    expect(store.can('a.view')).toBe(true);
    expect(store.can('b.edit')).toBe(true);
    expect(store.can('b.view')).toBe(false);
    expect(store.canAny(['x', 'b.edit'])).toBe(true);
    expect(store.canAny([])).toBe(false);
    expect(store.version()).toBe(5);
  });

  it('forgets them at sign-out', async () => {
    const store = await loaded();

    ready.set(false);
    TestBed.tick();

    expect(store.status()).toBe('idle');
    expect(store.can('administration.basic.companies.company.view')).toBe(false);
  });

  it('shares one fetch between everything that asks at once', async () => {
    const store = TestBed.inject(PermissionStore);

    const first = store.load();
    const second = store.ensureLoaded();
    http().expectOne(URL).flush({ version: 1, permissions: [] });
    ready.set(true);
    await Promise.all([first, second]);

    http().expectNone(URL);
  });

  it('does not fetch again to answer a guard when it already has them', async () => {
    const store = await loaded();

    await store.ensureLoaded();

    http().expectNone(URL);
  });

  it('fetches again when a response carries a newer version, but not for the same or an older one', async () => {
    const store = await loaded(5);
    vi.setSystemTime(Date.now() + 5_000);

    store.observe(5);
    store.observe(4);
    http().expectNone(URL);

    store.observe(6);
    http().expectOne(URL).flush({ version: 6, permissions: ['a.view'] });
    await vi.waitFor(() => expect(store.can('a.view')).toBe(true));
    expect(store.version()).toBe(6);
  });

  it('does not fetch more than once a second because of a burst of responses', async () => {
    const store = await loaded(5);

    store.observe(6);
    store.observe(7);

    http().expectNone(URL);
  });

  it('keeps what it has when a later fetch fails', async () => {
    const store = await loaded(5, ['a.view']);

    const again = store.load();
    http().expectOne(URL).flush(null, { status: 503, statusText: 'Unavailable' });
    await again;

    expect(store.status()).toBe('ready');
    expect(store.can('a.view')).toBe(true);
  });

  it('says it could not load the first time when that fails', async () => {
    const store = TestBed.inject(PermissionStore);
    ready.set(true);

    const result = store.load();
    http().expectOne(URL).flush(null, { status: 503, statusText: 'Unavailable' });
    await result;

    expect(store.status()).toBe('error');
    expect(store.can('anything')).toBe(false);
  });
});
