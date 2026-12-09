import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService } from '@erp/core';
import { APPEARANCE_STORAGE, DEFAULT_APPEARANCE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { afterEach, beforeEach, vi } from 'vitest';
import { AppearanceSync } from './appearance-sync';

const URL = '/api/v1/settings/preferences';

class MemoryStorage implements AppearanceStorage {
  value: string | null = null;
  read = () => this.value;
  write = (value: string) => {
    this.value = value;
  };
  clear = () => {
    this.value = null;
  };
}

describe('AppearanceSync', () => {
  const ready = signal(false);
  const root = document.documentElement;

  beforeEach(() => {
    ready.set(false);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: APPEARANCE_STORAGE, useValue: new MemoryStorage() },
        { provide: AuthService, useValue: { isReady: () => ready() } },
      ],
    });
  });

  afterEach(() => {
    TestBed.inject(HttpTestingController).verify();
    for (const attribute of ['data-theme', 'data-density', 'data-effects', 'style']) {
      root.removeAttribute(attribute);
    }
  });

  const http = () => TestBed.inject(HttpTestingController);
  const theme = () => TestBed.inject(ThemeService);

  async function signedIn(saved: Record<string, string> = { 'appearance.mode': 'dark', 'typography.scale': 'large' }) {
    const sync = TestBed.inject(AppearanceSync);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    http().expectOne(URL).flush({ settings: saved });
    await vi.waitFor(() => expect(sync.saved()).not.toBeNull());
    return sync;
  }

  it('applies the person\'s saved preferences after they sign in', async () => {
    await signedIn();

    expect(theme().mode()).toBe('dark');
    expect(theme().textScale()).toBe('large');
    expect(root.getAttribute('data-theme')).toBe('dark');
  });

  it('shows the defaults for what the person never chose', async () => {
    theme().setMode('dark');

    await signedIn({});

    expect(theme().settings()).toEqual(DEFAULT_APPEARANCE);
  });

  it('keeps what is on screen when the preferences cannot be fetched', async () => {
    const sync = TestBed.inject(AppearanceSync);
    theme().setMode('dark');
    TestBed.tick();
    ready.set(true);
    TestBed.tick();

    http().expectOne(URL).flush(null, { status: 503, statusText: 'Unavailable' });
    await new Promise((resolve) => setTimeout(resolve));

    expect(theme().mode()).toBe('dark');
    expect(sync.saved()).toBeNull();
  });

  it('goes back to the defaults, and forgets, at sign-out', async () => {
    await signedIn();

    ready.set(false);
    TestBed.tick();

    expect(theme().settings()).toEqual(DEFAULT_APPEARANCE);
    expect(TestBed.inject(AppearanceSync).saved()).toBeNull();
  });

  it('does not apply an answer that arrives after the person signed out', async () => {
    TestBed.inject(AppearanceSync);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    const pending = http().expectOne(URL);

    ready.set(false);
    TestBed.tick();
    pending.flush({ settings: { 'appearance.mode': 'dark' } });
    await new Promise((resolve) => setTimeout(resolve));

    expect(theme().mode()).toBe(DEFAULT_APPEARANCE.mode);
  });

  describe('a preview', () => {
    it('is unsaved until it is kept, and can be thrown away', async () => {
      const sync = await signedIn();
      expect(sync.hasUnsavedChanges()).toBe(false);

      theme().setMode('light');
      theme().setPrimarySeed('#7c3aed');
      expect(sync.hasUnsavedChanges()).toBe(true);

      sync.revert();

      expect(theme().mode()).toBe('dark');
      expect(theme().primarySeed()).toBeNull();
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('is kept by saving the whole set, and then is no longer a preview', async () => {
      const sync = await signedIn();
      theme().setMode('light');

      const saving = sync.save();
      const request = http().expectOne(URL);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body.settings).toMatchObject({ 'appearance.mode': 'light', 'typography.scale': 'large' });
      request.flush({ settings: request.request.body.settings });

      expect(await saving).toEqual({ ok: true });
      expect(sync.hasUnsavedChanges()).toBe(false);
      expect(sync.saved()).toMatchObject({ 'appearance.mode': 'light' });
    });

    it('stays a preview, and says why, when the server refuses it', async () => {
      const sync = await signedIn();
      theme().setMode('light');

      const saving = sync.save();
      http().expectOne(URL).flush({ status: 400, code: 'bad_request', detail: 'No.' }, { status: 400, statusText: 'Bad Request' });

      const result = await saving;
      expect(result.ok).toBe(false);
      expect(sync.hasUnsavedChanges()).toBe(true);
    });

    it('is reset to the defaults on the server and on screen', async () => {
      const sync = await signedIn();

      const resetting = sync.resetToDefaults();
      const request = http().expectOne(URL);
      expect(request.request.method).toBe('DELETE');
      request.flush(null, { status: 204, statusText: 'No Content' });

      expect(await resetting).toEqual({ ok: true });
      expect(theme().settings()).toEqual(DEFAULT_APPEARANCE);
      expect(sync.saved()).toEqual({});
    });
  });
});
