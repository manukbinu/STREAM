import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { afterEach, beforeEach } from 'vitest';
import { BrandingService, DEFAULT_BRANDING } from './branding-service';

describe('BrandingService', () => {
  beforeEach(() => TestBed.configureTestingModule({ providers: [provideHttpClient(), provideHttpClientTesting()] }));
  afterEach(() => TestBed.inject(HttpTestingController).verify());

  function create() {
    const service = TestBed.inject(BrandingService);
    TestBed.tick();
    return { service, http: TestBed.inject(HttpTestingController) };
  }

  it('shows the application\'s own name until the server has answered', () => {
    const { service, http } = create();
    http.expectOne('/api/v1/public/branding');

    expect(service.branding()).toEqual(DEFAULT_BRANDING);
    expect(service.displayName()).toBe('Company ERP');
  });

  it('shows what the server says, the company\'s name first', async () => {
    const { service, http } = create();

    http.expectOne('/api/v1/public/branding').flush({ applicationName: 'Company ERP', companyName: 'Northwind Traders', logoUrl: null, backgroundUrl: null });
    await Promise.resolve();
    TestBed.tick();

    expect(service.applicationName()).toBe('Company ERP');
    expect(service.displayName()).toBe('Northwind Traders');
  });

  it('keeps the defaults when the server cannot be reached', async () => {
    const { service, http } = create();

    http.expectOne('/api/v1/public/branding').flush(null, { status: 502, statusText: 'Bad Gateway' });
    await Promise.resolve();
    TestBed.tick();

    expect(service.branding()).toEqual(DEFAULT_BRANDING);
  });
});
