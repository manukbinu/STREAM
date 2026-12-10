import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal, type EnvironmentProviders, type Provider } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService, type PreferenceKey } from '../app/core/public-api';
import { AppearanceSync } from '../app/layout/appearance/appearance-sync';
import { APPEARANCE_STORAGE, type AppearanceStorage } from '../app/theme/public-api';
import { vi } from 'vitest';

// What the specs of the Settings screens share. They run the real theme engine and the real `AppearanceSync`, with the server stood in for by
// `HttpTestingController`: what a screen does is what is asserted, from the control a person presses to the request that is sent.

/** The browser's copy of the appearance, in memory. */
export class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

export const APPEARANCE_URL = '/api/v1/settings/appearance';
export const PREFERENCES_URL = '/api/v1/settings/preferences';

/** What `GET /api/v1/settings/appearance` says; what is not given is nothing. `values` is what applies: it defaults to what the person chose. */
export interface AppearanceSaid {
  values?: Record<string, string>;
  defaults?: Record<string, string>;
  locked?: PreferenceKey[];
  own?: Record<string, string>;
}

/**
 * The providers of a screen that talks to the theme engine and `AppearanceSync`: the application's HTTP, a signed-in person (when `signIn` is called), and the
 * browser's copy of the appearance in memory.
 */
export function appearanceHarness() {
  const ready = signal(false);
  const providers: (Provider | EnvironmentProviders)[] = [
    provideHttpClient(),
    provideHttpClientTesting(),
    { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
    { provide: AuthService, useValue: { isReady: () => ready() } },
  ];

  /** The person signs in: the server answers with what applies to them. Resolves to the sync that now holds it. */
  async function signIn(said: AppearanceSaid = {}): Promise<AppearanceSync> {
    const sync = TestBed.inject(AppearanceSync);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    TestBed.inject(HttpTestingController)
      .expectOne(APPEARANCE_URL)
      .flush({ values: said.values ?? said.own ?? {}, defaults: said.defaults ?? {}, locked: said.locked ?? [], own: said.own ?? {} });
    await vi.waitFor(() => expect(sync.saved()).not.toBeNull());
    return sync;
  }

  return { providers, signIn, ready };
}

/** The attributes and properties the theme engine writes on the page, taken off it so that the next spec starts clean. */
export function clearAppearanceFromPage(): void {
  const root = document.documentElement;
  for (const attribute of [...root.getAttributeNames()]) {
    root.removeAttribute(attribute);
  }
  root.removeAttribute('style');
  document.head.querySelectorAll('link[data-erp-font]').forEach((link) => link.remove());
}

/** Lets what was just done be drawn: a list is made in one pass and drawn in the next, and a control writes its value on the next microtask. */
export async function settle(rounds = 8): Promise<void> {
  for (let round = 0; round < rounds; round++) {
    TestBed.tick();
    await Promise.resolve();
  }
}
