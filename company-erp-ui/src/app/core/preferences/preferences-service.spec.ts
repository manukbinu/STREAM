import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { ApiError } from '../http/api-error';
import { PREFERENCE_KEYS, PreferencesService } from './preferences-service';

const URL = '/api/v1/settings/preferences';
const APPEARANCE_URL = '/api/v1/settings/appearance';

const EVERYTHING = {
  'appearance.mode': 'dark', 'appearance.density': 'compact', 'appearance.effects': 'off', 'appearance.depth': 'strong', 'appearance.primary': '#7c3aed',
  'appearance.secondary': '#0d9488', 'appearance.accent': '#facc15', 'appearance.background': '#0a1a2f', 'appearance.text': '#e8eef7',
  'typography.family': 'inter', 'typography.scale': 'large', 'typography.weight': 'medium',
  'navbar.style': 'solid', 'navbar.height': 'tall', 'navbar.position': 'scrolling',
  'sidebar.state': 'collapsed', 'sidebar.position': 'end', 'sidebar.style': 'solid',
  'layout.contentWidth': 'wide', 'layout.radius': 'round', 'layout.cardStyle': 'flat', 'layout.buttonStyle': 'flat', 'layout.tableStyle': 'striped',
  'layout.iconSize': 'small', 'layout.fieldStyle': 'outlined',
};

describe('PreferencesService', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const service = () => TestBed.inject(PreferencesService);

  it('knows the twenty-five settings of the Settings module', () => {
    expect(PREFERENCE_KEYS).toHaveLength(25);
    expect(Object.keys(EVERYTHING)).toEqual([...PREFERENCE_KEYS]);
  });

  describe('what applies to the person', () => {
    it('is the effective values, the organization\'s defaults and locks, and what the person chose themselves', async () => {
      const result = service().loadAppearance();
      http()
        .expectOne(APPEARANCE_URL)
        .flush({
          values: { 'appearance.mode': 'dark', 'layout.radius': 'round', 'typography.scale': 'large' },
          defaults: { 'appearance.mode': 'dark', 'layout.radius': 'round' },
          locked: ['appearance.mode', 'layout.radius'],
          own: { 'typography.scale': 'large', 'appearance.mode': 'light' },
        });

      expect(await result).toEqual({
        values: { 'appearance.mode': 'dark', 'layout.radius': 'round', 'typography.scale': 'large' },
        defaults: { 'appearance.mode': 'dark', 'layout.radius': 'round' },
        locked: ['appearance.mode', 'layout.radius'],
        own: { 'typography.scale': 'large', 'appearance.mode': 'light' },
      });
    });

    it('has nothing in it when nothing was said', async () => {
      const result = service().loadAppearance();
      http().expectOne(APPEARANCE_URL).flush({ values: {}, defaults: {}, locked: [], own: {} });

      expect(await result).toEqual({ values: {}, defaults: {}, locked: [], own: {} });
    });

    it('keeps only the settings it knows, and only values that are text, so a newer server never breaks this page', async () => {
      const result = service().loadAppearance();
      http()
        .expectOne(APPEARANCE_URL)
        .flush({
          values: { 'appearance.mode': 'dark', 'layout.sparkle': 'soft', 'typography.scale': 3, 'appearance.primary': null },
          defaults: { 'layout.sparkle': 'soft' },
          locked: ['appearance.mode', 'layout.sparkle', 7],
          own: { ...EVERYTHING, 'layout.sparkle': 'x' },
        });

      expect(await result).toEqual({ values: { 'appearance.mode': 'dark' }, defaults: {}, locked: ['appearance.mode'], own: EVERYTHING });
    });

    it('survives an answer that is not what it expected', async () => {
      const result = service().loadAppearance();
      http().expectOne(APPEARANCE_URL).flush({ locked: 'appearance.mode', own: ['appearance.mode'] });

      expect(await result).toEqual({ values: {}, defaults: {}, locked: [], own: {} });
    });

    it('fails when the server cannot say (the interceptor makes it an ApiError)', async () => {
      const result = service().loadAppearance();
      http().expectOne(APPEARANCE_URL).flush(null, { status: 503, statusText: 'Unavailable' });

      await expect(result).rejects.toMatchObject({ status: 503 });
    });
  });

  it('saves the whole set and answers with what the server kept', async () => {
    const result = service().save({ 'appearance.mode': 'light', 'appearance.primary': '#7C3AED' });
    const request = http().expectOne(URL);
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'light', 'appearance.primary': '#7C3AED' } });
    request.flush({ settings: { 'appearance.mode': 'light', 'appearance.primary': '#7c3aed' } });

    expect(await result).toEqual({ 'appearance.mode': 'light', 'appearance.primary': '#7c3aed' });
  });

  it('answers with what it kept even when a newer server adds settings of its own', async () => {
    const result = service().save({ 'appearance.mode': 'light' });
    http().expectOne(URL).flush({ settings: { ...EVERYTHING, 'layout.sparkle': 'x' } });

    expect(await result).toEqual(EVERYTHING);
  });

  it('reports a refusal with the field that was wrong', async () => {
    const result = service().trySave({ 'appearance.mode': 'purple' });
    http()
      .expectOne(URL)
      .flush({ status: 400, code: 'bad_request', detail: 'Fix it.', errors: { 'settings.appearance.mode': ['Choose light, dark or system.'] } }, { status: 400, statusText: 'Bad Request' });

    const outcome = await result;
    expect(outcome.ok).toBe(false);
    expect(outcome.ok ? undefined : outcome.error).toBeInstanceOf(ApiError);
    expect(outcome.ok ? {} : outcome.error.fieldErrors).toEqual({ 'settings.appearance.mode': ['Choose light, dark or system.'] });
  });

  it('is told, with its own code, when a setting the organization has locked is in the set', async () => {
    const result = service().trySave({ 'appearance.mode': 'light' });
    http()
      .expectOne(URL)
      .flush(
        { status: 400, code: 'settings.locked', detail: 'Some of these settings are set by your organization and cannot be changed.', errors: { 'settings.appearance.mode': ['This setting is set by your organization and cannot be changed.'] } },
        { status: 400, statusText: 'Bad Request' },
      );

    const outcome = await result;
    expect(outcome.ok ? '' : outcome.error.code).toBe('settings.locked');
    expect(outcome.ok ? {} : outcome.error.fieldErrors).toHaveProperty(['settings.appearance.mode']);
  });

  it('forgets the explicit values', async () => {
    const result = service().reset();
    const request = http().expectOne(URL);
    expect(request.request.method).toBe('DELETE');
    request.flush(null, { status: 204, statusText: 'No Content' });

    await expect(result).resolves.toBeUndefined();
  });
});
