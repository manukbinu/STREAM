import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthService, type PreferenceKey } from '@erp/core';
import { APPEARANCE_STORAGE, DEFAULT_APPEARANCE, ThemeService, type AppearanceStorage } from '@erp/theme';
import { afterEach, beforeEach, vi } from 'vitest';
import { AppearanceSync } from './appearance-sync';

const APPEARANCE = '/api/v1/settings/appearance';
const PREFERENCES = '/api/v1/settings/preferences';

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

interface Said {
  values?: Record<string, string>;
  defaults?: Record<string, string>;
  locked?: PreferenceKey[];
  own?: Record<string, string>;
}

const said = (parts: Said = {}) => ({ values: parts.values ?? parts.own ?? {}, defaults: parts.defaults ?? {}, locked: parts.locked ?? [], own: parts.own ?? {} });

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
    for (const attribute of [...root.getAttributeNames()]) {
      root.removeAttribute(attribute);
    }
    root.removeAttribute('style');
  });

  const http = () => TestBed.inject(HttpTestingController);
  const theme = () => TestBed.inject(ThemeService);

  async function signedIn(parts: Said = { own: { 'appearance.mode': 'dark', 'typography.scale': 'large' } }) {
    const sync = TestBed.inject(AppearanceSync);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    http().expectOne(APPEARANCE).flush(said(parts));
    await vi.waitFor(() => expect(sync.saved()).not.toBeNull());
    return sync;
  }

  it('applies what applies to the person after they sign in', async () => {
    await signedIn();

    expect(theme().mode()).toBe('dark');
    expect(theme().textScale()).toBe('large');
    expect(root.getAttribute('data-theme')).toBe('dark');
  });

  it('shows the defaults for what nobody chose', async () => {
    theme().setMode('dark');

    await signedIn({});

    expect(theme().settings()).toEqual(DEFAULT_APPEARANCE);
  });

  it('shows the organization\'s values, and keeps its defaults for the engine, which goes back to them on a reset', async () => {
    const sync = await signedIn({ values: { 'layout.radius': 'round', 'appearance.primary': '#0d9488' }, defaults: { 'layout.radius': 'round', 'appearance.primary': '#0d9488' } });

    expect(theme().layout().radius).toBe('round');
    expect(theme().primarySeed()).toBe('#0d9488');
    expect(sync.defaults()).toEqual({ 'layout.radius': 'round', 'appearance.primary': '#0d9488' });
    expect(theme().defaults()?.layout.radius).toBe('round');
  });

  it('has no organization defaults for the engine when the organization said nothing', async () => {
    await signedIn({});

    expect(theme().defaults()).toBeNull();
  });

  it('knows which settings the organization has locked', async () => {
    const sync = await signedIn({ values: { 'appearance.mode': 'dark' }, defaults: { 'appearance.mode': 'dark' }, locked: ['appearance.mode', 'navbar.height'] });

    expect(sync.isLocked('appearance.mode')).toBe(true);
    expect(sync.isLocked('navbar.height')).toBe(true);
    expect(sync.isLocked('layout.radius')).toBe(false);
    expect([...sync.locked()]).toEqual(['appearance.mode', 'navbar.height']);
  });

  it('keeps what is on screen when the appearance cannot be fetched', async () => {
    const sync = TestBed.inject(AppearanceSync);
    theme().setMode('dark');
    TestBed.tick();
    ready.set(true);
    TestBed.tick();

    http().expectOne(APPEARANCE).flush(null, { status: 503, statusText: 'Unavailable' });
    await new Promise((resolve) => setTimeout(resolve));

    expect(theme().mode()).toBe('dark');
    expect(sync.saved()).toBeNull();
    expect(sync.hasUnsavedChanges()).toBe(false);
  });

  it('goes back to the defaults, and forgets, at sign-out', async () => {
    const sync = await signedIn({ values: { 'appearance.mode': 'dark', 'layout.radius': 'round' }, defaults: { 'layout.radius': 'round' }, locked: ['layout.radius'] });

    ready.set(false);
    TestBed.tick();

    expect(theme().settings()).toEqual(DEFAULT_APPEARANCE);
    expect(theme().defaults()).toBeNull();
    expect(sync.saved()).toBeNull();
    expect(sync.isLocked('layout.radius')).toBe(false);
  });

  it('does not apply an answer that arrives after the person signed out', async () => {
    TestBed.inject(AppearanceSync);
    TestBed.tick();
    ready.set(true);
    TestBed.tick();
    const pending = http().expectOne(APPEARANCE);

    ready.set(false);
    TestBed.tick();
    pending.flush(said({ own: { 'appearance.mode': 'dark' } }));
    await new Promise((resolve) => setTimeout(resolve));

    expect(theme().mode()).toBe(DEFAULT_APPEARANCE.mode);
  });

  /** The next save, once it has been sent. */
  const nextSave = () => vi.waitFor(() => http().expectOne(PREFERENCES));

  describe('a preview', () => {
    it('is unsaved until it is kept, and can be thrown away', async () => {
      const sync = await signedIn();
      expect(sync.hasUnsavedChanges()).toBe(false);

      sync.preview('appearance.mode', 'light');
      sync.preview('appearance.primary', '#7c3aed');
      expect(sync.hasUnsavedChanges()).toBe(true);
      expect(sync.current()['appearance.mode']).toBe('light');

      sync.revert();

      expect(theme().mode()).toBe('dark');
      expect(theme().primarySeed()).toBeNull();
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('cannot change a setting the organization has locked', async () => {
      const sync = await signedIn({ values: { 'appearance.mode': 'dark' }, defaults: { 'appearance.mode': 'dark' }, locked: ['appearance.mode'] });

      sync.preview('appearance.mode', 'light');

      expect(theme().mode()).toBe('dark');
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('can be several settings at once, judged together, and leaves a locked one as it is', async () => {
      const sync = await signedIn({ values: { 'appearance.mode': 'dark' }, defaults: { 'appearance.mode': 'dark' }, locked: ['appearance.mode'] });

      sync.previewMany({ 'appearance.mode': 'light', 'appearance.background': '#0f1626', 'appearance.text': '#e8eef7', 'appearance.depth': 'strong' });

      expect(theme().mode()).toBe('dark');
      expect(theme().seeds()).toMatchObject({ background: '#0f1626', text: '#e8eef7' });
      expect(theme().depth()).toBe('strong');
      expect(theme().canSave()).toBe(true);
      expect(sync.hasUnsavedChanges()).toBe(true);
    });

    it('can be a colour, and no colour', async () => {
      const sync = await signedIn({});

      sync.preview('appearance.accent', '#facc15');
      expect(theme().seeds().accent).toBe('#facc15');

      sync.preview('appearance.accent', null);
      expect(theme().seeds().accent).toBeNull();
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('notices a change to any setting, not only the first few', async () => {
      const sync = await signedIn();

      sync.preview('navbar.height', 'tall');
      expect(sync.hasUnsavedChanges()).toBe(true);

      sync.revert();
      expect(sync.hasUnsavedChanges()).toBe(false);
      expect(theme().navbar().height).toBe('default');
    });

    it('is kept by saving what the person changed besides what they had, and then is no longer a preview', async () => {
      const sync = await signedIn();
      sync.preview('appearance.mode', 'system');

      const saving = sync.save();
      const request = await nextSave();
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'system', 'typography.scale': 'large' } });
      request.flush({ settings: request.request.body.settings });

      expect(await saving).toEqual({ ok: true });
      expect(sync.hasUnsavedChanges()).toBe(false);
      expect(sync.saved()).toEqual({ 'appearance.mode': 'system', 'typography.scale': 'large' });
    });

    it('does not pin everything the person did not touch: the organization\'s defaults keep reaching them', async () => {
      const sync = await signedIn({ values: { 'layout.radius': 'round' }, defaults: { 'layout.radius': 'round' } });
      sync.preview('navbar.style', 'solid');

      const saving = sync.save();
      const request = await nextSave();
      expect(request.request.body).toEqual({ settings: { 'navbar.style': 'solid' } });
      request.flush({ settings: request.request.body.settings });
      await saving;

      expect(theme().layout().radius).toBe('round');
    });

    it('never sends a setting the organization has locked, and forgets what was saved before it was locked', async () => {
      const sync = await signedIn({
        values: { 'appearance.mode': 'dark', 'typography.scale': 'large' },
        defaults: { 'appearance.mode': 'dark' },
        locked: ['appearance.mode'],
        own: { 'appearance.mode': 'light', 'typography.scale': 'large' },
      });
      sync.preview('layout.radius', 'round');

      const saving = sync.save();
      const request = await nextSave();
      expect(request.request.body).toEqual({ settings: { 'typography.scale': 'large', 'layout.radius': 'round' } });
      request.flush({ settings: request.request.body.settings });

      expect(await saving).toEqual({ ok: true });
      expect(theme().mode()).toBe('dark');
    });

    it('shows what the server stored, which is what applies from then on', async () => {
      const sync = await signedIn({});
      sync.preview('appearance.primary', '#7C3AED');

      const saving = sync.save();
      const request = await nextSave();
      request.flush({ settings: { 'appearance.primary': '#7c3aed' } });
      await saving;

      expect(theme().primarySeed()).toBe('#7c3aed');
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('is never kept when its colours cannot be read: nothing is sent, and it says why', async () => {
      const sync = await signedIn();
      theme().patch({ seeds: { background: '#ffffff', text: '#fafafa' } });
      expect(sync.hasUnsavedChanges()).toBe(true);

      const result = await sync.save();

      http().expectNone(PREFERENCES);
      expect(result.ok).toBe(false);
      expect(result.ok ? '' : result.error.message).toContain('Make the text darker');
      expect(result.ok ? '' : result.error.code).toBe('appearance.unreadable');
      expect(sync.hasUnsavedChanges()).toBe(true);
    });

    it('stays a preview, and says why, when the server refuses it', async () => {
      const sync = await signedIn();
      sync.preview('appearance.mode', 'light');

      const saving = sync.save();
      (await nextSave()).flush({ status: 400, code: 'bad_request', detail: 'No.' }, { status: 400, statusText: 'Bad Request' });

      const result = await saving;
      expect(result.ok).toBe(false);
      expect(sync.hasUnsavedChanges()).toBe(true);
    });

    it('is told, and shown what applies now, when the organization locked a setting since the page was opened', async () => {
      const sync = await signedIn({});
      sync.preview('layout.radius', 'round');

      const saving = sync.save();
      (await nextSave()).flush(
        { status: 400, code: 'settings.locked', detail: 'Some of these settings are set by your organization and cannot be changed.', errors: { 'settings.layout.radius': ['This setting is set by your organization and cannot be changed.'] } },
        { status: 400, statusText: 'Bad Request' },
      );
      await vi.waitFor(() => http().expectOne(APPEARANCE).flush(said({ values: { 'layout.radius': 'sharp' }, defaults: { 'layout.radius': 'sharp' }, locked: ['layout.radius'] })));

      const result = await saving;
      expect(result.ok).toBe(false);
      expect(result.ok ? '' : result.error.message).toContain('Your organization has just set one of these settings');
      expect(sync.isLocked('layout.radius')).toBe(true);
      expect(theme().layout().radius).toBe('sharp');
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('is not saved when the person has signed out meanwhile, and does not come back on the next person\'s screen', async () => {
      const sync = await signedIn({});
      sync.preview('appearance.mode', 'dark');

      const saving = sync.save();
      const request = await nextSave();
      ready.set(false);
      TestBed.tick();
      request.flush({ settings: { 'appearance.mode': 'dark' } });

      expect(await saving).toEqual({ ok: true });
      expect(theme().settings()).toEqual(DEFAULT_APPEARANCE);
      expect(sync.saved()).toBeNull();
    });

    it('asks the server again for what it holds, and saves nothing it does not know: the person\'s other choices would be lost', async () => {
      const sync = TestBed.inject(AppearanceSync);
      TestBed.tick();
      ready.set(true);
      TestBed.tick();
      http().expectOne(APPEARANCE).flush(null, { status: 503, statusText: 'Unavailable' });
      await new Promise((resolve) => setTimeout(resolve));
      sync.preview('appearance.mode', 'dark');

      const saving = sync.save();
      (await vi.waitFor(() => http().expectOne(APPEARANCE))).flush(null, { status: 503, statusText: 'Unavailable' });
      const result = await saving;

      http().expectNone(PREFERENCES);
      expect(result.ok ? '' : result.error.code).toBe('appearance.not_loaded');
    });

    it('shows what the server holds, and asks for the change again, when the first answer was lost: a change cannot be told from what was not loaded', async () => {
      const sync = TestBed.inject(AppearanceSync);
      TestBed.tick();
      ready.set(true);
      TestBed.tick();
      http().expectOne(APPEARANCE).flush(null, { status: 503, statusText: 'Unavailable' });
      await new Promise((resolve) => setTimeout(resolve));
      sync.preview('appearance.mode', 'dark');

      const saving = sync.save();
      (await vi.waitFor(() => http().expectOne(APPEARANCE))).flush(said({ own: { 'typography.scale': 'large' } }));
      const result = await saving;

      http().expectNone(PREFERENCES);
      expect(result.ok ? '' : result.error.code).toBe('appearance.loaded_just_now');
      expect(theme().textScale()).toBe('large');
      expect(theme().mode()).toBe('light');
      expect(sync.saved()).toEqual({ 'typography.scale': 'large' });
    });
  });

  describe('asking the server again', () => {
    it('shows what applies now: the organization\'s new defaults and locks, which the person may have just changed', async () => {
      const sync = await signedIn({ own: { 'layout.radius': 'round' } });
      expect(sync.isLocked('layout.radius')).toBe(false);

      const refreshing = sync.refresh();
      http().expectOne(APPEARANCE).flush(said({ values: { 'layout.radius': 'sharp' }, defaults: { 'layout.radius': 'sharp' }, locked: ['layout.radius'], own: { 'layout.radius': 'round' } }));
      await refreshing;

      expect(sync.isLocked('layout.radius')).toBe(true);
      expect(theme().layout().radius).toBe('sharp');
      expect(sync.base('layout.radius')).toBe('sharp');
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('keeps what it had when the server cannot say', async () => {
      const sync = await signedIn({ own: { 'layout.radius': 'round' } });

      const refreshing = sync.refresh();
      http().expectOne(APPEARANCE).flush(null, { status: 503, statusText: 'Unavailable' });
      await refreshing;

      expect(theme().layout().radius).toBe('round');
      expect(sync.saved()).toEqual({ 'layout.radius': 'round' });
    });
  });

  describe('forgetting what the person chose', () => {
    it('forgets it for the settings named, keeps the rest, and shows what applies instead', async () => {
      const sync = await signedIn({
        values: { 'appearance.mode': 'dark', 'typography.scale': 'large', 'layout.radius': 'round' },
        defaults: { 'layout.radius': 'round' },
        own: { 'appearance.mode': 'dark', 'typography.scale': 'large' },
      });

      const resetting = sync.reset(['appearance.mode', 'appearance.density']);
      const request = await nextSave();
      expect(request.request.body).toEqual({ settings: { 'typography.scale': 'large' } });
      request.flush({ settings: request.request.body.settings });

      expect(await resetting).toEqual({ ok: true });
      expect(theme().mode()).toBe('light');
      expect(theme().textScale()).toBe('large');
      expect(theme().layout().radius).toBe('round');
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('goes back to what the organization says for what it forgets', async () => {
      const sync = await signedIn({ values: { 'layout.radius': 'round' }, defaults: { 'layout.radius': 'sharp' }, own: { 'layout.radius': 'round' } });
      expect(theme().layout().radius).toBe('round');

      const resetting = sync.reset(['layout.radius']);
      const request = await nextSave();
      expect(request.request.body).toEqual({ settings: {} });
      request.flush({ settings: {} });
      await resetting;

      expect(theme().layout().radius).toBe('sharp');
    });

    it('sends no request, and only puts the preview back, when the person has chosen nothing of their own for them', async () => {
      const sync = await signedIn({ own: { 'typography.scale': 'large' } });
      sync.preview('navbar.height', 'tall');

      const result = await sync.reset(['navbar.style', 'navbar.height', 'navbar.position']);

      http().expectNone(PREFERENCES);
      expect(result).toEqual({ ok: true });
      expect(theme().navbar().height).toBe('default');
      expect(sync.hasUnsavedChanges()).toBe(false);
    });

    it('works whatever the colours on screen are, even ones that could not be saved', async () => {
      const sync = await signedIn({ own: { 'appearance.mode': 'dark' } });
      theme().patch({ seeds: { background: '#ffffff', text: '#fafafa' } });
      expect(theme().canSave()).toBe(false);

      const resetting = sync.reset(['appearance.mode', 'appearance.background', 'appearance.text']);
      const request = await nextSave();
      request.flush({ settings: {} });

      expect(await resetting).toEqual({ ok: true });
      expect(theme().canSave()).toBe(true);
      expect(theme().seeds().background).toBeNull();
    });

    it('does not send a setting the organization has locked, which the server would refuse', async () => {
      const sync = await signedIn({
        values: { 'appearance.mode': 'dark', 'typography.scale': 'large' },
        defaults: { 'appearance.mode': 'dark' },
        locked: ['appearance.mode'],
        own: { 'appearance.mode': 'light', 'typography.scale': 'large' },
      });

      const resetting = sync.reset(['layout.radius', 'typography.scale']);
      const request = await nextSave();
      expect(request.request.body).toEqual({ settings: {} });
      request.flush({ settings: {} });

      expect(await resetting).toEqual({ ok: true });
    });

    it('says why, and changes nothing, when the server refuses', async () => {
      const sync = await signedIn({ own: { 'appearance.mode': 'dark' } });

      const resetting = sync.reset(['appearance.mode']);
      (await nextSave()).flush(null, { status: 503, statusText: 'Unavailable' });

      const result = await resetting;
      expect(result.ok).toBe(false);
      expect(theme().mode()).toBe('dark');
      expect(sync.saved()).toEqual({ 'appearance.mode': 'dark' });
    });

    it('cannot, when what the server holds was never heard: it would take the person\'s other choices away', async () => {
      const sync = TestBed.inject(AppearanceSync);
      TestBed.tick();
      ready.set(true);
      TestBed.tick();
      http().expectOne(APPEARANCE).flush(null, { status: 503, statusText: 'Unavailable' });
      await new Promise((resolve) => setTimeout(resolve));

      const resetting = sync.reset(['appearance.mode']);
      (await vi.waitFor(() => http().expectOne(APPEARANCE))).flush(null, { status: 503, statusText: 'Unavailable' });

      expect((await resetting).ok).toBe(false);
      http().expectNone(PREFERENCES);
    });
  });
});
