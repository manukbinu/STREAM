import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { ApiError } from '../http/api-error';
import { PreferencesService } from './preferences-service';

const URL = '/api/v1/settings/preferences';

describe('PreferencesService', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  const http = () => TestBed.inject(HttpTestingController);
  const service = () => TestBed.inject(PreferencesService);

  it('reads what the person has chosen', async () => {
    const result = service().load();
    http().expectOne(URL).flush({ settings: { 'appearance.mode': 'dark', 'typography.scale': 'large' } });

    expect(await result).toEqual({ 'appearance.mode': 'dark', 'typography.scale': 'large' });
  });

  it('is empty when nothing was chosen', async () => {
    const result = service().load();
    http().expectOne(URL).flush({ settings: {} });

    expect(await result).toEqual({});
  });

  it('ignores a key it does not know and a value that is not text, so a newer server never breaks this page', async () => {
    const result = service().load();
    http().expectOne(URL).flush({ settings: { 'appearance.mode': 'dark', 'layout.radius': 'soft', 'typography.scale': 3, 'appearance.primary': null } });

    expect(await result).toEqual({ 'appearance.mode': 'dark' });
  });

  it('saves the whole set and answers with what the server kept', async () => {
    const result = service().save({ 'appearance.mode': 'light', 'appearance.primary': '#7C3AED' });
    const request = http().expectOne(URL);
    expect(request.request.method).toBe('PUT');
    expect(request.request.body).toEqual({ settings: { 'appearance.mode': 'light', 'appearance.primary': '#7C3AED' } });
    request.flush({ settings: { 'appearance.mode': 'light', 'appearance.primary': '#7c3aed' } });

    expect(await result).toEqual({ 'appearance.mode': 'light', 'appearance.primary': '#7c3aed' });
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

  it('forgets the explicit values', async () => {
    const result = service().reset();
    const request = http().expectOne(URL);
    expect(request.request.method).toBe('DELETE');
    request.flush(null, { status: 204, statusText: 'No Content' });

    await expect(result).resolves.toBeUndefined();
  });
});
