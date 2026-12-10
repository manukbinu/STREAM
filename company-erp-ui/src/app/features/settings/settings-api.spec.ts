import { HttpEventType, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { firstValueFrom, toArray } from 'rxjs';
import { afterEach, beforeEach } from 'vitest';
import { SettingsApi } from './settings-api';
import type { MediaAsset, SettingsTheme } from './settings-models';

const BASE = '/api/v1/settings';

const MEDIA: MediaAsset = { id: 7, purpose: 'login-logo', fileName: 'logo.png', contentType: 'image/png', size: 5120, width: 256, height: 128, url: '/api/v1/public/media/7' };

describe('SettingsApi', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const api = () => TestBed.inject(SettingsApi);

  describe('the organization\'s defaults and locks', () => {
    it('reads what the organization says about each setting', async () => {
      const result = firstValueFrom(api().organizationDefaults());
      http()
        .expectOne(`${BASE}/organization-defaults`)
        .flush({ settings: { 'appearance.mode': { value: 'dark', locked: true }, 'layout.radius': { value: null, locked: true }, 'navbar.height': { value: 'tall', locked: false } } });

      expect(await result).toEqual({
        'appearance.mode': { value: 'dark', locked: true },
        'layout.radius': { value: null, locked: true },
        'navbar.height': { value: 'tall', locked: false },
      });
    });

    it('is empty when the organization said nothing, and ignores what it does not know', async () => {
      const result = firstValueFrom(api().organizationDefaults());
      http().expectOne(`${BASE}/organization-defaults`).flush({ settings: { 'layout.sparkle': { value: 'x', locked: true }, 'layout.radius': 'round' } });

      expect(await result).toEqual({});
    });

    it('sends everything at once, which replaces what was said before, and answers with what is kept', async () => {
      const result = firstValueFrom(api().saveOrganizationDefaults({ 'appearance.mode': { value: 'dark', locked: true }, 'layout.radius': { value: null, locked: true } }));
      const request = http().expectOne(`${BASE}/organization-defaults`);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({ settings: { 'appearance.mode': { value: 'dark', locked: true }, 'layout.radius': { value: null, locked: true } } });
      request.flush({ settings: { 'appearance.mode': { value: 'dark', locked: true }, 'layout.radius': { value: null, locked: true } } });

      expect(await result).toEqual({ 'appearance.mode': { value: 'dark', locked: true }, 'layout.radius': { value: null, locked: true } });
    });
  });

  describe('themes', () => {
    const wire = { id: 3, name: 'Ocean', scope: 'personal', values: { 'appearance.mode': 'dark', 'appearance.primary': '#0d9488' }, version: 2 };

    it('are a plain list: the person\'s own, then the organization\'s', async () => {
      const result = firstValueFrom(api().themes());
      http()
        .expectOne(`${BASE}/themes`)
        .flush([wire, { id: 9, name: 'Northwind', scope: 'organization', values: {}, version: 1 }]);

      expect(await result).toEqual<SettingsTheme[]>([
        { id: 3, name: 'Ocean', scope: 'personal', values: { 'appearance.mode': 'dark', 'appearance.primary': '#0d9488' }, version: 2 },
        { id: 9, name: 'Northwind', scope: 'organization', values: {}, version: 1 },
      ]);
    });

    it('leaves out what is not a theme', async () => {
      const result = firstValueFrom(api().themes());
      http().expectOne(`${BASE}/themes`).flush([wire, { name: 'No id' }, null, 'x', { id: 1, name: 'No version', scope: 'personal', values: {} }]);

      expect(await result).toHaveLength(1);
    });

    it('are none when the answer is not a list', async () => {
      const result = firstValueFrom(api().themes());
      http().expectOne(`${BASE}/themes`).flush({ themes: [] });

      expect(await result).toEqual([]);
    });

    it('keeps only the settings that are text', async () => {
      const result = firstValueFrom(api().themes());
      http().expectOne(`${BASE}/themes`).flush([{ ...wire, values: { 'appearance.mode': 'dark', 'appearance.depth': 3, 'appearance.effects': null } }]);

      expect((await result)[0].values).toEqual({ 'appearance.mode': 'dark' });
    });

    it('are created with a name, who they are for, and their values', async () => {
      const result = firstValueFrom(api().createTheme({ name: 'Ocean', scope: 'organization', values: { 'appearance.mode': 'dark' } }));
      const request = http().expectOne(`${BASE}/themes`);
      expect(request.request.method).toBe('POST');
      expect(request.request.body).toEqual({ name: 'Ocean', scope: 'organization', values: { 'appearance.mode': 'dark' } });
      request.flush({ ...wire, scope: 'organization' }, { status: 201, statusText: 'Created' });

      expect((await result).scope).toBe('organization');
    });

    it('are renamed by sending them again with the version they were read at', async () => {
      const theme: SettingsTheme = { id: 3, name: 'Ocean', scope: 'personal', values: { 'appearance.mode': 'dark' }, version: 2 };
      const result = firstValueFrom(api().updateTheme(theme, { name: 'Deep sea' }));
      const request = http().expectOne(`${BASE}/themes/3`);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual({ name: 'Deep sea', scope: 'personal', values: { 'appearance.mode': 'dark' }, version: 2 });
      request.flush({ ...wire, name: 'Deep sea', version: 3 });

      expect(await result).toMatchObject({ name: 'Deep sea', version: 3 });
    });

    it('are deleted', async () => {
      const result = firstValueFrom(api().deleteTheme(3), { defaultValue: undefined });
      const request = http().expectOne(`${BASE}/themes/3`);
      expect(request.request.method).toBe('DELETE');
      request.flush(null, { status: 204, statusText: 'No Content' });

      await expect(result).resolves.toBeNull();
    });

    it('fail with a fault, not a theme of nothing, when the server answers a save with something else', async () => {
      const result = firstValueFrom(api().createTheme({ name: 'Ocean', values: {} }));
      http().expectOne(`${BASE}/themes`).flush({ ok: true }, { status: 201, statusText: 'Created' });

      await expect(result).rejects.toThrow('did not describe the theme');
    });
  });

  describe('the sign-in page', () => {
    it('reads what it says and shows, and the pictures with what describes them', async () => {
      const result = firstValueFrom(api().loginPage());
      http()
        .expectOne(`${BASE}/login-page`)
        .flush({
          headline: 'Welcome',
          message: 'Hello',
          accentColor: '#0d9488',
          backgroundColor: '#0f2a22',
          logoAssetId: 7,
          backgroundAssetId: null,
          logo: MEDIA,
          background: null,
        });

      expect(await result).toEqual({ headline: 'Welcome', message: 'Hello', accentColor: '#0d9488', backgroundColor: '#0f2a22', logoAssetId: 7, backgroundAssetId: null, logo: MEDIA, background: null });
    });

    it('is empty when it has not been said anything', async () => {
      const result = firstValueFrom(api().loginPage());
      http().expectOne(`${BASE}/login-page`).flush({ headline: null, message: null, accentColor: null, backgroundColor: null, logoAssetId: null, backgroundAssetId: null, logo: null, background: null });

      expect(await result).toEqual({ headline: null, message: null, accentColor: null, backgroundColor: null, logoAssetId: null, backgroundAssetId: null, logo: null, background: null });
    });

    it('is saved whole, with the ids of the pictures it has', async () => {
      const input = { headline: 'Welcome', message: null, accentColor: '#0d9488', backgroundColor: null, logoAssetId: 7, backgroundAssetId: null };
      const result = firstValueFrom(api().saveLoginPage(input));
      const request = http().expectOne(`${BASE}/login-page`);
      expect(request.request.method).toBe('PUT');
      expect(request.request.body).toEqual(input);
      request.flush({ ...input, logo: MEDIA, background: null });

      expect(await result).toMatchObject({ headline: 'Welcome', logoAssetId: 7, logo: MEDIA });
    });
  });

  describe('a picture', () => {
    const file = () => new File([new Uint8Array([137, 80, 78, 71])], 'logo.png', { type: 'image/png' });

    it('is sent as a form with what it is for and the file, and tells how far it has got, then what the server made of it', async () => {
      const events = firstValueFrom(api().uploadMedia('login-logo', file()).pipe(toArray()));
      const request = http().expectOne(`${BASE}/media`);
      expect(request.request.method).toBe('POST');
      const form = request.request.body as FormData;
      expect(form.get('purpose')).toBe('login-logo');
      expect((form.get('file') as File).name).toBe('logo.png');

      request.event({ type: HttpEventType.UploadProgress, loaded: 2, total: 4 });
      request.event({ type: HttpEventType.UploadProgress, loaded: 4, total: 4 });
      request.flush(MEDIA, { status: 201, statusText: 'Created' });

      expect(await events).toEqual([
        { kind: 'progress', fraction: 0.5 },
        { kind: 'progress', fraction: 1 },
        { kind: 'done', media: MEDIA },
      ]);
    });

    it('does not know how far it has got when the size is not known', async () => {
      const events = firstValueFrom(api().uploadMedia('login-background', file()).pipe(toArray()));
      const request = http().expectOne(`${BASE}/media`);
      request.event({ type: HttpEventType.UploadProgress, loaded: 2 });
      request.flush({ ...MEDIA, purpose: 'login-background' }, { status: 201, statusText: 'Created' });

      expect((await events)[0]).toEqual({ kind: 'progress', fraction: 0 });
    });

    it('is a fault when the server does not say what it kept', async () => {
      const events = firstValueFrom(api().uploadMedia('login-logo', file()).pipe(toArray()));
      http().expectOne(`${BASE}/media`).flush({ id: 'seven' }, { status: 201, statusText: 'Created' });

      await expect(events).rejects.toThrow('did not describe the picture');
    });
  });
});
